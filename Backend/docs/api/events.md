# Events & approval

An event always belongs to an organization. Only active `Owner`/`Manager`
members of an active organization create, edit, submit, pause, resume, delete
or cancel its events. A Platform Admin approves, rejects or hides. Every status
change is recorded in `EventApprovalHistories`.

## Status flow

```text
Draft ──submit──► PendingApproval ──approve──► Published ◄──resume── Paused
  ▲                  │      ▲                    │  │ └──pause──────────▲
  │                  │      └──key-field edit────┘  │
  │                  └──reject──► Rejected ──(edit, submit)──► PendingApproval
  │                                                 └──admin hide──► Hidden
any status that has not ended or been cancelled ──cancel──► Cancelled (UC16)
```

- **BR01:** approving publishes the event right away. `Approved` is kept only
  for events approved before this change; they can still be published with
  `POST /publish`.
- **FR17, BR02:** editing the title, category, start/end time, venue, address
  or city of a `Published` or `Paused` event sends it back to
  `PendingApproval` (sales stop, admins are notified as a resubmission). The
  description and images can be edited freely. Tickets already sold stay
  valid and still pass check-in. Re-approval keeps the first `publishedAt`.
  Re-approval always publishes (UC23 step 5), also for an event that was
  `Paused` before the edit; the organizer can pause it again.
- **UC14 step 4:** the start time must still be in the future when saving, so
  an event that has already started can no longer be edited.
- **FR19, BR01, UC07 exception 5:** only a `Published` event sells. When it is
  `Paused`, `Hidden`, `Cancelled` or back in `PendingApproval`, new
  reservations (`422 EVENT_NOT_SALEABLE`), new orders from an earlier hold
  (`422 EVENT_NOT_SALEABLE`) and new payments (`POST /api/payments/create`,
  `422`) are refused; those holds expire and release their tickets (UC28). A
  payment already started before the pause still completes on its callback
  (UC08 flow 4A), and its tickets are issued. `resume` puts the event back on
  sale.
- **FR67:** an admin can hide a `Published` or `Paused` event. The organizer
  cannot resume, publish, edit or delete it; the only way out is cancel.
  Tickets already sold stay valid and still pass check-in (UC21 rejects only
  cancelled or refunded tickets); invalidating them is part of cancel and
  refund (UC16).

The table lives in `EventStatusTransitions` (Application layer); every service
checks it. A disallowed transition returns `409`.

| Status | Edit (`PUT`) | Public | Tickets on sale |
|---|---|---|---|
| `Draft`, `Rejected` | yes | no (Owner/Manager can preview) | no |
| `PendingApproval` | no (cancel is allowed) | no | no |
| `Approved` (old data only) | no | no | no |
| `Published` | yes; key fields → `PendingApproval`; `ticketTypes` must be `null` | yes | yes |
| `Paused` | same as `Published` | no | no |
| `Hidden` | no | no | no |
| `Cancelled`, `Completed` | no | no | no |

Policies:

- **Ticket types of a published event** change only through
  [ticket-types.md](ticket-types.md), which checks sold quantities. A `PUT`
  with `ticketTypes` on a `Published`/`Paused` event, or on one that was ever
  published or has reservations (for example rejected after a key-field edit),
  returns
  `400 { error: { code: "TICKET_TYPES_LOCKED" }, message }`.
- **Cancel (UC16)** works from every status that has not ended or been
  cancelled. An event that has ended returns `409` (UC16 exception 1). Until
  refunds exist (FR21), cancel is also blocked (`409`) while any ticket type
  has reserved or sold tickets.
- **Delete (FR20, BR10, UC14 3C)** removes an event that has no sold tickets,
  together with its child rows and its expired or cancelled holds and orders
  that were never paid.
  - Sold tickets or money received or possibly on its way → `409 { error: {
    code: "EVENT_HAS_SALES" }, message }`; use cancel instead. This covers:
    - a paid or refunded order;
    - a succeeded or refunded payment, including "money received, no ticket"
      from UC08 exception 2;
    - a payment still pending after its order expired, because money can
      arrive late and the admin handles it in UC24.
  - Still inside a hold window → `409 { error: { code:
    "EVENT_HAS_PENDING_ORDERS" }, message }`; pause sales and retry after the
    hold expires. This covers an active or not yet released hold, and an order
    waiting for payment that has not expired.
  - Orders are never moved to `Expired` yet, so expiry is read from
    `ExpiresAt`.
  - A `Hidden` event cannot be deleted (`409`), so the hide reason is kept.
- **`Completed` has no endpoint or background job yet.** Ended events simply
  drop out of the public list.

## Endpoints

| Method | Path | Who | Result |
|---|---|---|---|
| `POST` | `/api/organizations/{organizationId}/events` | Owner/Manager | `201` `Draft` event |
| `GET` | `/api/organizations/{organizationId}/events?status=` | Owner/Manager | `200` array, newest first |
| `PUT` | `/api/events/{eventId}` | Owner/Manager | `200`; `Draft`/`Rejected`/`Published`/`Paused` (see FR17 above) |
| `POST` | `/api/events/{eventId}/submit` | Owner/Manager | `Draft`/`Rejected` → `PendingApproval`, admins notified; `409` from any other status |
| `POST` | `/api/events/{eventId}/publish` | Owner/Manager | `Approved` → `Published` (old data only); `409` from any other status, including `PendingApproval` |
| `POST` | `/api/events/{eventId}/pause` | Owner/Manager | `Published` → `Paused` |
| `POST` | `/api/events/{eventId}/resume` | Owner/Manager | `Paused` → `Published` |
| `DELETE` | `/api/events/{eventId}` | Owner/Manager | `204`; `409 EVENT_HAS_SALES` if tickets were sold or money received; `409 EVENT_HAS_PENDING_ORDERS` while a hold or payment is pending; `409` if `Hidden` |
| `POST` | `/api/events/{eventId}/cancel` | Owner/Manager | → `Cancelled` from any status not ended or cancelled; optional body `{ "reason": "..." }`; `409` if ended |
| `GET` | `/api/events` | anyone | `200` published, not ended; filters and paging below |
| `GET` | `/api/events/{slug}` | anyone | `200` if `Published`; Owner/Manager also see other statuses; else `404` |
| `GET` | `/api/events/{eventId}` | anyone | Same as by slug; kept for existing clients |
| `GET` | `/api/admin/events?status=` | PlatformAdmin | Default `PendingApproval`, oldest first |
| `GET` | `/api/admin/events/pending-count` | PlatformAdmin | `{ "count": n }` |
| `POST` | `/api/admin/events/{eventId}/approve` | PlatformAdmin | `PendingApproval` → `Published`; optional `{ "note": "..." }`; `400` if no active ticket type or the event has ended |
| `POST` | `/api/admin/events/{eventId}/reject` | PlatformAdmin | `PendingApproval` → `Rejected`; `{ "note": "reason" }` required |
| `POST` | `/api/admin/events/{eventId}/hide` | PlatformAdmin | `Published`/`Paused` → `Hidden`; `{ "note": "reason" }` required; returns `{ event, paidOrderCount }` |
| `POST` | `/api/events` | Organizer | Create and submit in one step (see below) |
| `GET` | `/api/events/mine` | Organizer | Events of every org where caller is Owner/Manager |

`/api/platform-admin/events/...` still answers the same admin routes. It
is an alias kept for clients built before `/api/admin/events`; new code should
use `/api/admin`.

`?status=` takes a status name (case-insensitive, numbers not accepted).
Anything else returns `400 { message, errors }`.

**BR13: every organizer route above (create, edit, submit, publish, pause,
resume, delete, cancel, `mine`, ticket types, staff assignment) also needs the
`Organizer` system role.** Without it the call gets `403` with
`{ "error": { "code": "ORGANIZER_REQUIRED" }, "message": "..." }`, before any
organization check, even for an `Owner`/`Manager` member. A
customer becomes an Organizer by applying (`POST /api/organizer-applications`)
and being approved by an admin. Public reads, saved events and check-in are
unchanged.

### Quick create: `POST /api/events`

This route serves the quick "create my event" flow for Organizers. It creates
the event and submits it right away (history: `Draft → PendingApproval`).

- Without `organizationId`, the event goes to the caller's **personal
  organization**, created on the first event and named after `organizerName`
  (or the user's full name). The caller becomes its `Owner`.
- With `organizationId`, the caller must be `Owner`/`Manager` there.
- At least one ticket type is required.

Creating organizations explicitly (`POST /api/organizations`) still requires
the `Organizer` system role.

## Request bodies

`POST /api/organizations/{id}/events` and `PUT /api/events/{id}`:

```json
{
  "title": "Đêm nhạc Hà Nội",
  "description": "<p>HTML từ trình soạn thảo</p>",
  "categoryId": "0d6f2a1e-6c1b-4b1e-9a51-1f0a8d6e3b01",
  "venueName": "Nhà hát Lớn",
  "address": "1 Tràng Tiền",
  "city": "Hà Nội",
  "startsAt": "2026-12-01T19:00:00+07:00",
  "endsAt": "2026-12-01T22:00:00+07:00",
  "ticketTypes": [
    {
      "name": "VIP",
      "description": "",
      "price": 500000,
      "totalQuantity": 50,
      "maxQuantityPerOrder": 4,
      "saleStartsAt": "2026-11-01T00:00:00+07:00",
      "saleEndsAt": "2026-12-01T18:00:00+07:00"
    }
  ]
}
```

- `ticketTypes`: `null` (or omitted) keeps the current ticket types, which can
  be managed separately via `/api/events/{id}/ticket-types`. An array replaces
  them all. Replacing is safe because `Draft`/`Rejected` events were never on
  sale.
- `POST /api/events` takes the same body plus `organizationId`,
  `organizerName` and `organizerInfo`.
- For online events, the frontend maps the meeting link to `address` and
  uses `"Online"` for `venueName`/`city`.

### Validation

These rules return `400 { message, errors[] }`:

- start in the future;
- end after start;
- unique ticket names;
- valid sale window that closes before the event ends;
- `maxQuantityPerOrder ≤ totalQuantity`.

When `ticketTypes` is `null`, the kept ticket types are rechecked against the
new dates.

Submitting additionally requires:

- at least one active ticket type;
- a start in the future;
- an active category (`400` if it was deactivated after the draft was made).

Publishing requires:

- an event that has not ended;
- at least one active ticket type.

## Public search: `GET /api/events`

| Query | Meaning |
|---|---|
| `q` | Title contains (case-insensitive) |
| `categoryId` | Category id |
| `city` | City equals (case-insensitive) |
| `from`, `to` | `startsAt` within range (ISO 8601) |
| `minPrice`, `maxPrice` | At least one active ticket type priced in range |
| `page` (default 1), `pageSize` (default 20, max 100) | Paging |

The response body is a plain array of `EventResponse`, ordered by `startsAt`.
The total match count is in the `X-Total-Count` header, which CORS exposes.

Invalid parameters return `400` `ValidationProblemDetails`. Examples:
`pageSize=0`, `minPrice > maxPrice`, `from > to`.

Query names are bound case-insensitively. Swagger lists them in PascalCase
(`PageSize`), and validation error keys are PascalCase too, as everywhere else
in this API.

Only `Published` events of active organizations that have not ended are
listed.

## Responses

- **Organization, admin and lifecycle endpoints:** return
  `ManagedEventResponse`, which is the public `EventResponse` plus
  `createdByUserId`, `createdByName`, `createdByEmail`, `lastReviewNote` and
  `lastReviewedAt`. `lastReview*` is the latest decision taken on a pending
  event (approve or reject).
- **Public endpoints:** return `EventResponse` and never include creator or
  review data.
- **Field formats:** `status` is the enum name, dates are ISO 8601 and nulls
  are written.

| Case | Status | Body |
|---|---|---|
| DataAnnotations failure | `400` | `application/problem+json` (`ValidationProblemDetails`) |
| Business validation, inactive category, bad `?status=` | `400` | `{ "message", "errors"? }` |
| No / invalid token | `401` | empty |
| Not PlatformAdmin on `/api/admin/...` | `403` | `{ "error": { "code": "FORBIDDEN" }, "message" }` |
| Organization `Staff` | `403` | `{ "message" }` |
| Not a member of the organization, unknown event | `404` | `{ "message" }` |
| Disallowed transition, concurrent change (row version), cancel with tickets sold | `409` | `{ "message" }` |

Error conventions:
[event-categories.md#response-conventions-used-here](event-categories.md#response-conventions-used-here).

Error conventions that differ across modules:

- Ticket types use `{ code, message }` with `422`.
- Reservations and orders use `{ error: { code } }`.

The event API keeps the `{ message, errors? }` shape it already used. The team
should still pick one style for all modules.

## Known limitation

Reservation creation reads the event status before it locks inventory. A
reservation racing with a `cancel` can therefore slip through. This is
pre-existing behaviour of the reservation flow and is not changed here.

## Admin notification

On each submission and resubmission:

1. **In-app:** the event shows up in `pending-count` and the pending list.
2. **Email:** one BCC message to every active Platform Admin is queued in the
   email outbox ([email-outbox.md](email-outbox.md)).
   - It reuses the `PasswordResetEmail` SMTP settings.
   - Set `EventApproval__AdminReviewUrl` to include a link to the admin review
     page.
   - If SMTP is not configured, no email is sent, but the event still appears
     in the pending list.
   - Email problems never fail the request; the outbox retries failed sends.

## Organizer notification (FR50, UC23)

After an admin approves or rejects an event, and the change is saved, one BCC
email is queued in the email outbox for every active `Owner`/`Manager` of the event's organization (the
member and the account must both be active). It states the decision and the
admin's note (the rejection reason, or the approval note, default
`Đã duyệt.`). It uses the same SMTP settings as above; email problems never
fail the request. Hiding an event (`/hide`) sends nothing.
