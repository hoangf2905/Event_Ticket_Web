# Organizer applications (FR10, FR66, UC04-3B, UC22-4C)

A customer asks to become an Organizer (Ban tổ chức). A Platform Admin
approves or rejects the request. Only Organizers can create and manage events
(BR13, see [events.md](events.md)).

| Method | Path | Who | Success |
|---|---|---|---|
| `POST` | `/api/organizer-applications` | signed in, not Organizer/Admin | `201` the new application, status `Pending` |
| `GET` | `/api/organizer-applications/mine` | signed in | `200` the caller's applications, newest first |
| `GET` | `/api/admin/organizer-applications?status=` | PlatformAdmin | `200` array; default `Pending` (oldest first), otherwise most recently reviewed first |
| `POST` | `/api/admin/organizer-applications/{id}/approve` | PlatformAdmin | `200` application, status `Approved`; body `{ "note": "..." }` optional |
| `POST` | `/api/admin/organizer-applications/{id}/reject` | PlatformAdmin | `200` application, status `Rejected`; body `{ "note": "..." }` required |

`?status=` takes `Pending`, `Approved` or `Rejected` (case-insensitive;
numbers are not accepted). Anything else returns `400 { message, errors }`.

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
phone 30, description 2000 characters. Invalid bodies return `400`
(validation problem). The web form is stricter: phone `0` followed by 9–10
digits, description at least 20 characters.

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
  "reviewedAt": "2026-12-21T04:00:00+00:00"
}
```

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
| `409` | `CONFLICT` | The applicant's account changed at the same moment. Retry. |

Customers and Organizers calling the admin routes get `403`; anonymous
callers get `401`.

## What approval does

All in one database transaction:

1. The request moves from `Pending` to `Approved` with a conditional update,
   so two admins approving at once cannot both succeed: the second gets
   `ORGANIZER_APPLICATION_ALREADY_REVIEWED`.
2. The applicant's other system roles are removed and `Organizer` is added
   (one role per account, BR12).
3. An audit entry `organizer-application.approve` is written with
   `{ status, roles }` before and after. Rejection writes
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

After the decision is saved, the applicant gets an email with the result and
the note. It uses the `PasswordResetEmail` SMTP settings. If SMTP is not
configured nothing is sent, and the result is still visible on the account
page. Email failures are logged and never fail the request.
