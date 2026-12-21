# Organizer applications (FR10, FR66, UC04-3B, UC22-4C)

A customer asks to become an Organizer (Ban tổ chức). A Platform Admin
approves or rejects the request. Only Organizers can create and manage events
(BR13, see [events.md](events.md)).

| Method | Path | Who | Success |
|---|---|---|---|
| `POST` | `/api/organizer-applications` | signed in, not Organizer/Admin | `201` the new application, status `Pending` |
| `GET` | `/api/organizer-applications/mine` | signed in | `200` the caller's applications, newest first |
| `GET` | `/api/admin/organizer-applications?status=&page=&pageSize=` | PlatformAdmin | `200` one page (array) plus header `X-Total-Count`; default `Pending` (oldest first), otherwise most recently reviewed first |
| `POST` | `/api/admin/organizer-applications/{id}/approve` | PlatformAdmin | `200` application, status `Approved`; body `{ "note": "..." }` optional |
| `POST` | `/api/admin/organizer-applications/{id}/reject` | PlatformAdmin | `200` application, status `Rejected`; body `{ "note": "..." }` required |

`?status=` takes `Pending`, `Approved` or `Rejected` (case-insensitive;
numbers are not accepted). Anything else returns `400 { message, errors }`.

The admin list is paginated (NFR10), like `GET /api/events`: `page` from 1
(default 1), `pageSize` 1–100 (default 20). Out-of-range values return `400`.
The body is a plain array; the total number of matching requests is in the
`X-Total-Count` header (exposed through CORS).

## Request body (submit)

```json
{
  "organizationName": "CLB Âm nhạc HUCE",
  "contactEmail": "clb@huce.edu.vn",
  "contactPhone": "0912345678",
  "description": "Tổ chức đêm nhạc sinh viên"
}
```

All fields are required. Limits: name 150, email 256 (valid address),
description 2000 characters. The phone must be `0` followed by 9–10 digits
(10–11 digits in total, NFR04); the API and the web form use the same rule.
Invalid bodies return `400` (validation problem).

## Response

```json
{
  "id": "1f0e…",
  "userId": "8a2b…",
  "applicantName": "Nguyễn Văn A",
  "applicantEmail": "a@example.com",
  "organizationName": "CLB Âm nhạc HUCE",
  "contactEmail": "clb@huce.edu.vn",
  "contactPhone": "0912345678",
  "description": "Tổ chức đêm nhạc sinh viên",
  "status": "Rejected",
  "reviewNote": "Thiếu thông tin liên hệ của tổ chức",
  "createdAt": "2026-12-21T03:15:00+00:00",
  "reviewedAt": "2026-12-21T04:00:00+00:00",
  "applicantSystemRoles": ["Customer"]
}
```

`applicantSystemRoles` is the applicant's role **now**, not when they applied.
The admin page uses it to flag applicants who are already an Organizer or an
Admin. The account page uses it to tell "approved and still an Organizer" from
"approved, but an admin has since changed the role back to Customer": in the
second case the user can apply again.

`reviewNote` is the rejection reason, or the approval note (default
`Đã duyệt.`). Times are UTC; the web shows Vietnam time (BR15).

## Errors

All errors use `{ "error": { "code": "..." }, "message": "..." }`.

| Status | Code | When |
|---|---|---|
| `409` | `ORGANIZER_APPLICATION_PENDING` | Submit while a request is still pending (UC04 exception 4). The body also has `application`: the pending request, so the client can show its status. |
| `409` | `ALREADY_ORGANIZER` | Submit by an Organizer or Admin; approve when the applicant has meanwhile become an Admin (the role is not changed, BR12). |
| `404` | `ORGANIZER_APPLICATION_NOT_FOUND` | Unknown id. |
| `409` | `ORGANIZER_APPLICATION_ALREADY_REVIEWED` | The request is no longer pending: another admin handled it (UC22 exception 3). Reload the list. |
| `400` | `NOTE_REQUIRED` | Reject without a reason (empty or only spaces). |
| `409` | `CONFLICT` | The applicant's account changed at the same moment, or the database chose this request as a deadlock victim. Nothing was saved. Retry. |

Customers and Organizers calling the admin routes get `403` with
`{ "error": { "code": "FORBIDDEN" }, "message": "..." }`; anonymous callers
get `401`.

## What approval does

All in one database transaction:

1. The request moves from `Pending` to `Approved` with a conditional update,
   so two admins approving at once cannot both succeed: the second gets
   `ORGANIZER_APPLICATION_ALREADY_REVIEWED`.
2. The applicant's other system roles are removed and `Organizer` is added
   (one role per account, BR12).
3. The organization from the request becomes the applicant's *personal*
   organization (FR10, FR13, UC14): it is created with the requested name,
   contact email, phone and description, and the applicant is its `Owner`.
   If the applicant already has a personal organization (for example from an
   earlier approval, or from an event created before this rule), its name,
   contact email, phone and description are replaced with the approved
   values. An organization an admin has locked stays locked.
   Events created without `organizationId` belong to this organization, so
   the organizer does not type the organizer name again on the event form.
4. An audit entry `organizer-application.approve` is written with
   `{ status, roles, organization }` before and after. Rejection writes
   `organizer-application.reject` with `{ status }` and the reason.

The security stamp is **not** changed: the user's current session keeps
working, and the new role takes effect at the next login or token refresh
(`POST /api/auth/refresh-token`), as UC22 step 6 says. The web page calls the
refresh itself when the user clicks "Vào kênh Ban tổ chức".

A rejected applicant can submit a new request. Only one `Pending` request per
user can exist; the filtered unique index
`IX_OrganizerApplications_UserId_Pending` enforces this even when two submits
race.

## Notification (FR50)

After the decision is saved, an email with the result and the note is queued
for the applicant in the email outbox (see [email-outbox.md](email-outbox.md)),
which sends it in the background and retries on failure. It uses the
`PasswordResetEmail` SMTP settings. If SMTP is not configured nothing is
queued, and the result is still visible on the account page. Email problems
never fail the request.
