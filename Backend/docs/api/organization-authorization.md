# Organization & check-in authorization

Organization roles live in `OrganizationMembers` and are checked per request
through `IOrganizationAuthorizer` (never embedded in the JWT). A membership
counts only when both the member and the organization are active. Callers
outside the organization get `404`, not `403`, so resource existence is not
leaked.

## Creating an organization

`POST /api/organizations` requires the `Organizer` **system** role (policy
`Organizer`), granted by a Platform Admin:

```http
PUT /api/platform-admin/users/{userId}/system-role
{ "role": "Organizer" }
```

The role change rotates the user's `SecurityStamp`, so they must log in again
to receive the new claim. `Customer` and `PlatformAdmin` get `403`.
The creator becomes the organization's `Owner`. Revoking `Organizer` later
only blocks creating *new* organizations; existing memberships are untouched.
Buying tickets only needs an authenticated account, so Organizers can still
book.

Managing events also needs the `Organizer` role (BR13): customers apply with
`POST /api/organizer-applications` and an admin approves. An Organizer's first
event without `organizationId` automatically creates a *personal*
organization they own. See [events.md](events.md).

### Organizer role on organization routes (BR12, BR13)

Organization data belongs to Organizers. Every `/api/organizations` route
except `GET /api/organizations/mine` uses the `Organizer` policy: view,
update, members, roles, status and ownership transfer. A caller without the
role gets `403` with code `ORGANIZER_REQUIRED` before any membership check.
`GET /mine` stays open to every signed-in user and only lists their own
active memberships. Each item has `isPersonal: true` for the caller's
personal organization (the one created when their organizer application was
approved).

Only Organizer accounts can be an organization's `Owner` or `Manager`.
Adding a member as Owner/Manager, changing a member's role to Manager, or
transferring ownership to an account without the `Organizer` role returns
`400 { "message" }`. `Staff` can be any active account. Organization
membership does not grant check-in: scanning is done by `CheckInStaff`
accounts assigned per event (see below).

Migration `UpgradeExistingOrganizers` promoted every customer who was an
active `Owner`/`Manager` before this rule to `Organizer`, with one
`user.assign-role` audit entry each (actor: system).

## Permission matrix

Defined once in `OrganizationPermissions`.

| Action | Owner | Manager | Staff |
|---|:-:|:-:|:-:|
| View organization | ✔ | ✔ | ✔ |
| Update organization, list members | ✔ | ✔ | |
| Add member, change role, activate/deactivate, transfer ownership | ✔ | | |
| Assign / revoke event check-in staff | ✔ | ✔ | |
| Validate / check in tickets | | | |

Ticket scanning belongs to `CheckInStaff` accounts only (FR42), not to any
organization role. A `PlatformAdmin` can also assign or revoke staff.

Exactly one active `Owner` per organization is enforced by the filtered unique
index `IX_OrganizationMembers_SingleActiveOwner`
(`[Role] = 1 AND [IsActive] = 1`).

## Member management (Owner only)

### `PUT /api/organizations/{organizationId}/members/{memberId}/role`

```json
{ "role": 2 }
```

`2` = Manager, `3` = Staff. The Owner cannot be changed here (`409`); use
ownership transfer.

### `PUT /api/organizations/{organizationId}/members/{memberId}/status`

```json
{ "isActive": false }
```

Deactivating a member does not touch event check-in assignments: those belong
to `CheckInStaff` accounts, not to members. The Owner cannot be deactivated
(`409`).

### `POST /api/organizations/{organizationId}/transfer-ownership`

```json
{ "newOwnerMemberId": "<member id>" }
```

The target must be another active member whose account is active. In one
transaction the current Owner becomes `Manager` and the target becomes
`Owner`. A concurrent transfer that loses the race returns `409`.

## Event check-in staff (UC20, FR42)

Base route: `/api/events/{eventId}/staff`. Allowed: the organization's
`Owner`/`Manager` (account role `Organizer`) or a `PlatformAdmin`.

| Method | Path | Body |
|---|---|---|
| `GET` | `/` | |
| `GET` | `/lookup?email=nv@example.com` | |
| `POST` | `/` | `{ "staffEmail": "nv@example.com", "note": "Ca tối, cổng A" }` |
| `DELETE` | `/{assignmentId}` | |

Staff accounts are created by a `PlatformAdmin`
(`POST /api/platform-admin/users`, role `CheckInStaff`); organizers assign them
by email. `note` is optional, at most 100 characters (shift or gate).

UC20 steps 3–4: the organizer first looks the person up
(`GET /lookup` → `{ "userId", "fullName", "email", "alreadyAssigned" }`, nothing
changes), then confirms with `POST /`. Lookup and assignment answer
`404 STAFF_NOT_FOUND` both for an unknown email and for an account without the
`CheckInStaff` role (UC20 exception 1), so organizers cannot probe customer
emails.

| Case | Response | Code |
|---|---|---|
| Event missing, or caller is not a member | `404` | `EVENT_NOT_FOUND` |
| Member without `Owner`/`Manager` | `403` | `FORBIDDEN` |
| No active `CheckInStaff` account with that email | `404` | `STAFF_NOT_FOUND` |
| Staff already actively assigned (including concurrent requests) | `409` | `STAFF_ALREADY_ASSIGNED` |
| Event never approved (`PublishedAt` empty), `Cancelled`, `Completed` or already ended | `409` | `EVENT_NOT_ASSIGNABLE` |
| Revoke on a `Cancelled`/`Completed`/ended event | `409` | `EVENT_NOT_ASSIGNABLE` |
| Unknown assignment | `404` | `ASSIGNMENT_NOT_FOUND` |

An approved event stays assignable while `Paused`, `Hidden` or re-submitted
for approval after an edit. Revoking sets `IsActive = false` (rows are kept
because `CheckIns` reference them); assigning the same account again
reactivates the row with the new note. A successful assignment emails the
staff member the event name, time, venue and note through the email outbox.

### `GET /api/check-in/my-events` (`CheckInStaff` only)

Events the caller is actively assigned to, from an active organization, that
were approved, are not cancelled/completed and have not ended, ordered by start
time, with the check-in window:

```json
[{ "eventId": "…", "title": "…", "startsAt": "…", "endsAt": "…",
   "venueName": "…", "address": "…", "status": "Published", "note": "Cổng A",
   "checkInOpensAt": "…", "checkInClosesAt": "…" }]
```

Migration `StaffAssignmentByUser` moved existing assignments from
`OrganizationMemberId` to the member's account (`StaffUserId`) without losing
rows; its `Down` refuses (error 50001) when an assignment belongs to an account
that is not a member of the event's organization.

## Check-in (UC21, BR09, FR43–FR47)

Base route: `/api/events/{eventId}/check-in`. The caller must be an active
`CheckInStaff` account holding an active assignment for **this** event, and
the event's organization must be active. Organizer accounts cannot scan.

| Method | Path | Body |
|---|---|---|
| `POST` | `/validate` | `{ "qrToken": "..." }` or `{ "ticketCode": "TKT-XXXX-XXXX-XXXX" }` |
| `POST` | `/` | `{ "qrToken": "...", "gateName": "Gate A", "note": null }` (or `ticketCode`) |
| `GET` | `/stats` | |

Send exactly one of `qrToken` and `ticketCode`, otherwise `400`. The ticket
code is the manual fallback when the QR cannot be read (UC21 2A); surrounding
spaces and letter case are ignored. `validate` only looks the ticket up and
records nothing; `POST /` is the scan at the gate.

Check-in is open from `CheckIn:OpensBeforeStart` (default `02:00:00`) before
`startsAt` until `endsAt`.

Status codes follow sequence diagram 4S: "not found / wrong event / outside
the window" → `400`, "already used / cancelled" → `409`.

| Case (in this order) | Response | Code |
|---|---|---|
| Not a `CheckInStaff` account, or no active assignment for the event | `403` | `CHECK_IN_NOT_ASSIGNED` |
| Outside the check-in window | `400` + `window: { opensAt, closesAt }` | `CHECK_IN_OUTSIDE_WINDOW` |
| QR token or ticket code does not exist (fake) | `400` | `TICKET_NOT_FOUND` |
| Ticket belongs to another event (no ticket details returned) | `400` | `TICKET_WRONG_EVENT` |
| Ticket already checked in (including concurrent scans) | `409` + `ticket.checkedInAt` of the earlier check-in | `TICKET_ALREADY_CHECKED_IN` |
| Ticket cancelled / order refunded or cancelled / event cancelled | `409` + `reason` + `ticket` | `TICKET_NOT_VALID` |

`reason` is one of `TICKET_CANCELLED`, `ORDER_REFUNDED`, `ORDER_CANCELLED`,
`ORDER_NOT_PAID`, `EVENT_CANCELLED`. Every error body has
`{ "error": { "code" }, "message" }` with a Vietnamese message to show.

A successful check-in returns the ticket with `status: "Used"` and
`checkedInAt`; the check-in row stores the time and the staff assignment
(FR44), and an `Information` log line records ticket, event, staff, assignment
and gate (NFR14).

BR08 lists an `Expired` ticket state; tickets have no stored `Expired` status,
an ended event's tickets are refused by the check-in window instead. The customer email is masked (`cu***@example.com`).

### Anomalies (FR46, for UC25)

Each refused `POST /` for a fake, wrong-event, reused or unusable ticket, or a
scan outside the check-in window (activity diagram 4A), writes a `Warning` log
and one `CheckInAnomalies` row: `EventId` (where it was scanned), `TicketId`
(null when fake), `StaffUserId`, `Kind` (`1` UnknownTicket, `2` WrongEvent,
`3` TicketReused, `4` TicketNotUsable, `5` OutsideWindow),
`Detail` (the `reason` code) and `OccurredAt`. Raw QR tokens are never stored.
Deleting an event without sales also deletes its anomaly rows.

### `GET /stats` (FR47)

```json
{ "eventId": "…", "checkedIn": 120, "sold": 450 }
```

`sold` counts tickets of `Paid` orders that are not cancelled; `checkedIn`
counts check-ins of the event's tickets. Allowed (FR47: staff and organizer):
assigned staff and the organization's `Owner`/`Manager`; otherwise
`403 FORBIDDEN`.

## My tickets

`GET /api/tickets/mine`: tickets from the caller's paid orders. Raw QR tokens
are never returned in this list.
