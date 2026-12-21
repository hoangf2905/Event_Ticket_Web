# Admin audit logs (FR70, UC27-3A)

| Method | Path | Who | Success |
|---|---|---|---|
| `GET` | `/api/admin/audit-logs` | PlatformAdmin | `200` array of log entries, total in `X-Total-Count` |

Other roles get `403`; anonymous callers get `401`.

Actions done by the system rather than an admin (for example the migration
that promoted existing organizers) have `actorUserId: null`,
`actorName: "Hệ thống"` and `actorEmail: ""`.

```json
{
  "id": "6c9b1f0e-2f1a-4d3b-9e55-0a7c3d2b1e44",
  "actorUserId": "a1b2c3d4-0000-0000-0000-000000000001",
  "actorEmail": "admin@eventgo.local",
  "actorName": "Admin",
  "action": "event.reject",
  "targetType": "Event",
  "targetId": "3f6e2a10-9b7c-4d21-8e3a-5c4b2a1f0e99",
  "beforeJson": "{\"status\":\"PendingApproval\",\"lastReviewNote\":null}",
  "afterJson": "{\"status\":\"Rejected\",\"lastReviewNote\":\"Thiếu ảnh.\"}",
  "reason": "Thiếu ảnh.",
  "ipAddress": "127.0.0.1",
  "correlationId": "5f0c2d9a8b7e4f3aa1c2d3e4f5a6b7c8",
  "createdAt": "2026-12-21T03:15:00+00:00"
}
```

## Query parameters

All optional, camelCase. Results are newest first; entries with the same
`createdAt` are ordered by `id` descending, so paging never repeats or skips
an entry.

| Name | Meaning |
|---|---|
| `actorUserId` | Only actions by this admin |
| `action` | Exact action name (see below) |
| `targetType` | `Event`, `User`, `EventCategory`, `OrganizerApplication` |
| `targetId` | Id of the affected object, e.g. an event id |
| `correlationId` | Request id from the `X-Correlation-Id` response header; matches the `CorrelationId` field in the server log |
| `from`, `to` | `createdAt` range (ISO 8601); `from` must not be after `to` |
| `page` | Default `1`, minimum `1` |
| `pageSize` | Default `20`, range `1–100` |

An invalid value returns `400` with validation details.

## Actions recorded

| Action | Target | `beforeJson` / `afterJson` |
|---|---|---|
| `event.approve` | `Event` | `{ status, lastReviewNote }` / `{ status, lastReviewNote }` |
| `event.reject` | `Event` | `{ status, lastReviewNote }` / `{ status, lastReviewNote }`; `reason` = rejection note |
| `event.hide` | `Event` | `{ status }` / `{ status }`; `reason` = hide note |
| `user.assign-role` | `User` | `{ roles }` / `{ roles }` |
| `user.update-status` | `User` | `{ isActive }` / `{ isActive }` |
| `category.create` | `EventCategory` | `null` / `{ name, slug, description, isActive }` |
| `category.update` | `EventCategory` | `{ name, slug, description, isActive }` / same |
| `category.update-status` | `EventCategory` | `{ name, slug, description, isActive }` / same |

`user.create` and `organizer-application.*` are reserved for
the features that add those admin actions.

## Guarantees

- The log row is written in the same database transaction as the admin
  action. A failed action (`4xx`, concurrency conflict, rollback) leaves no
  row, and a successful action always has one.
- Passwords and tokens are never stored in `beforeJson` / `afterJson`.
- `ipAddress` is the caller's remote address as seen by the API.
- Every API response carries an `X-Correlation-Id` header, including `500`
  errors, and browsers can read it (exposed through CORS). The same id is
  stored in `correlationId`.
