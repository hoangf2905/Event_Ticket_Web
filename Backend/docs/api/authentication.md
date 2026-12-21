# Authentication and account lifecycle

Base route: `/api/auth`.

The API uses ASP.NET Core Identity with bearer JWTs. Access tokens currently
expire after the configured `Jwt:AccessTokenMinutes` (15 minutes by default).
Every authenticated request reloads the user and rejects the token when the
account is inactive, locked, missing, or its `SecurityStamp` no longer matches.

## Public endpoints

### `POST /api/auth/register`

```json
{
  "fullName": "Example User",
  "email": "user@example.com",
  "password": "Strong!Pass123",
  "confirmPassword": "Strong!Pass123"
}
```

Creates an active Identity account and atomically assigns the `Customer`
system role. Identity normalizes the email, hashes the password, and enforces
the configured password policy. The API does not require email confirmation.

Success: `201 Created`. Duplicate and invalid requests return `400` without
confirming that a particular email already exists.

### `POST /api/auth/login`

```json
{
  "email": "user@example.com",
  "password": "Strong!Pass123"
}
```

Success: `200 OK` with `accessToken`, `tokenType`, `expiresAt`, `user`,
`refreshToken` and `refreshTokenExpiresAt` (the last two fields are additive).
The JWT contains `sub`, `jti`, `iat`, email, system role claims, and a
`security_stamp` claim. Wrong credentials, unknown users, inactive users, and
locked users all receive the same `401 Unauthorized` response.

### `POST /api/auth/forgot-password`

```json
{
  "email": "user@example.com"
}
```

Success: `202 Accepted` with the same neutral message for known and unknown
accounts. For an active account, Identity generates its password-reset token
and the SMTP adapter sends a reset link. Tokens and recipient addresses are
not logged. Delivery failures are recorded without the token or address and
the public response remains neutral to prevent account enumeration.

### `POST /api/auth/reset-password`

```json
{
  "email": "user@example.com",
  "token": "identity-reset-token",
  "newPassword": "New!Strong123",
  "confirmPassword": "New!Strong123"
}
```

Identity validates the one-hour reset token and password policy. A successful
password hash change rotates `SecurityStamp`, invalidating existing JWTs and
preventing reset-token reuse. Invalid/expired/used tokens return a generic
`400 Bad Request`.

## Authenticated account endpoints

All endpoints below require `Authorization: Bearer <accessToken>`.

### `GET /api/auth/me`

Returns only public account data:

```json
{
  "id": "00000000-0000-0000-0000-000000000000",
  "fullName": "Example User",
  "email": "user@example.com",
  "phoneNumber": "+84901234567",
  "systemRoles": ["Customer"],
  "createdAt": "2026-09-20T00:00:00+00:00",
  "mustChangePassword": false
}
```

`mustChangePassword` is `true` for an account an admin created with a temporary
password that has not been changed yet (see below). The login and refresh
responses carry the same `user` object.

Password hashes, security/concurrency stamps, lockout data, and internal
tokens are never returned.

### `PUT /api/auth/me`

```json
{
  "fullName": "Updated Name",
  "phoneNumber": "+84901234567"
}
```

Only `fullName` and `phoneNumber` are allowlisted. The client cannot update
IDs, email confirmation, activity status, roles, lockout fields, password
metadata, or organization membership through this contract.

### `POST /api/auth/change-password`

```json
{
  "currentPassword": "Strong!Pass123",
  "newPassword": "New!Strong123",
  "confirmPassword": "New!Strong123"
}
```

Requires the current password and the existing Identity password policy.
Success rotates `SecurityStamp`; all existing JWTs must be replaced by a new
login.

### `POST /api/auth/logout`

Success: `204 No Content`.

Logout preserves the existing account-wide behavior: it rotates
`SecurityStamp`, invalidating all JWTs and refresh sessions for the account.
It is not a current-device-only logout. There is no in-memory blacklist.

### `POST /api/auth/refresh-token`

Anonymous, rate-limited with the existing `auth` policy. Request:

```json
{ "refreshToken": "<opaque token returned by login or refresh>" }
```

Success: `200 OK`, same AuthResponse as login. Invalid, expired, revoked,
already rotated, inactive/locked/deleted users and changed SecurityStamp all
return generic `401` with `message`. Binding errors return `400`.
No userId or expired access token is required or trusted.

Tokens contain 64 cryptographically random bytes, Base64 encoded; only their
SHA-256 hashes are persisted in RefreshTokens. Atomic conditional consumption
and successor insertion run in one database transaction. Concurrent requests
using the same token produce at most one valid successor; reused predecessors
are rejected and do not revoke independent login sessions. There is no refresh
grace period. Clients must serialize refresh requests.

Jwt:RefreshTokenDays defaults to 7 (valid range 1–30). The expiry is absolute
from login and is inherited by every successor. Rotation cannot extend it.
Logout, password changes/resets and administrative security-stamp changes
invalidate refresh sessions as well as access tokens. RevokedAt tracks rotation;
SecurityStamp mismatch is also revocation even when RevokedAt is null.
Refresh tokens never authenticate protected routes. JWTs retain the existing
15-minute default lifetime, 30-second validation clock skew, HS256-only signing,
issuer/audience/signature/lifetime checks and live account checks.

Migration `AddRefreshTokenRotation` adds only RefreshTokens and its FK/indexes;
apply it before deploying the new login/refresh service. Existing access tokens
continue to work; existing clients can ignore the additive login fields.
Use HTTPS and store credentials securely. Tokens and Authorization headers must
not be logged. Token-table retention/cleanup remains an operational follow-up.

## Platform Admin endpoints

Base route: `/api/platform-admin/users`. These endpoints require the
`PlatformAdmin` policy, backed by the Identity `PlatformAdmin` system role.

### `GET /api/platform-admin/users?email={email}`

Looks up an account by email (case-insensitive) so an admin can get its `id`
before assigning a role or changing status. Returns `UserResponse` plus
`isActive`; `404` when no account matches, `400` for an invalid email.

### `POST /api/platform-admin/users` (UC22 flow 4D, FR65)

Creates a **Check-in staff** or **Admin** account. Customers register themselves
and Organizers are approved from an application (BR13), so only these two roles
are accepted.

```json
{
  "fullName": "Nguyễn Văn Soát",
  "email": "soatve@example.com",
  "phoneNumber": "0912345678",
  "role": "CheckInStaff"
}
```

`role` is `CheckInStaff` or `PlatformAdmin` (case-insensitive). The phone must
be `0` followed by 9–10 digits.

`201`:

```json
{
  "user": { "id": "…", "email": "soatve@example.com", "systemRoles": ["CheckInStaff"], "isActive": true, "mustChangePassword": true, "…": "…" },
  "temporaryPassword": "kR7#pX2mQa9v"
}
```

The temporary password is 12 random characters (upper case, lower case, digit
and symbol). **This response is the only place it appears**: it is never
logged, emailed or written to the audit log. The admin gives it to the person.
The audit entry `user.create` stores `{ email, fullName, role, mustChangePassword }`.

| Case | Status | Code |
|---|---|---|
| Other role | `400` | `INVALID_ROLE` |
| Email already has an account | `409` | `EMAIL_EXISTS` |
| Caller is no longer an active admin | `403` | `FORBIDDEN` |

### Changing the temporary password (UC01 flow 6C)

Until the user changes the temporary password, every API except the ones below
returns `403 { "error": { "code": "PASSWORD_CHANGE_REQUIRED" }, "message" }`:

- `POST /api/auth/change-password`
- `GET /api/auth/me`
- `POST /api/auth/logout`
- `POST /api/auth/refresh-token`
- public endpoints that work without a token (event list and so on)

The flag is read from the database when the token is validated, so a token
obtained with the refresh token is still blocked. Changing the password, or
resetting it through the forgot-password email, clears the flag. Changing the
password rotates the security stamp, so the user signs in again with the new
password.

### `PUT /api/platform-admin/users/{userId}/system-role`

```json
{
  "role": "PlatformAdmin"
}
```

Allowed values are `Customer`, `Organizer`, `CheckInStaff` and `PlatformAdmin`
(case-insensitive).
A user holds exactly one system role; assigning a new one replaces the old one.
A Platform Admin cannot
change their own system role. A successful role change rotates the target
user's `SecurityStamp`, so stale role claims stop working immediately.

### `PUT /api/platform-admin/users/{userId}/status`

```json
{
  "isActive": false
}
```

`IsActive=false` is long-term administrative deactivation. It is distinct
from Identity lockout, which remains the temporary brute-force protection.
The caller cannot change their own status. Every status change rotates the
target user's `SecurityStamp`.

### Admin guards

Both endpoints run in a `Serializable` transaction and re-read the caller's
role from the database instead of trusting the JWT claim:

| Case | Response |
|---|---|
| Caller is no longer an active `PlatformAdmin` (e.g. demoted concurrently) | `403` |
| Change would leave no active `PlatformAdmin` | `409` |
| Deactivating a user who is the active `Owner` of an active organization | `409`; transfer ownership first |
| SQL Server deadlock victim between two concurrent admin changes | `409`; retry |

## Default authorization

A fallback policy requires an authenticated user on every endpoint without
explicit authorization metadata. Public endpoints (`register`, `login`,
`forgot-password`, `reset-password`) opt out with `[AllowAnonymous]`; any new
public endpoint must do the same.

## Role boundaries

- System roles: `Customer`, `Organizer`, `CheckInStaff`, `PlatformAdmin` in
  `AspNetRoles` / `AspNetUserRoles` (BR12, one per account).
  `Organizer` is required to create an organization (seeded by migration
  `20261016160000_SeedOrganizerRole`). `CheckInStaff` scans tickets for the
  events it is assigned to (seeded by `20261221072800_SeedCheckInStaffRole`).
  Check-in staff and admins cannot apply to become an Organizer
  (`409 ALREADY_ORGANIZER`).
- Organization roles: `Owner`, `Manager`, `Staff` in `OrganizationMembers`.

Organization roles never produce a `PlatformAdmin` JWT claim and never grant
cross-organization access. Organization authorization continues to query
current membership at resource scope rather than embedding memberships in JWTs.

Migration `20260920150000_SeedSystemRoles` inserts the two system roles. It
does not create an initial Platform Admin account. The first Platform Admin
must be provisioned through an approved deployment/operations process; the
public API never self-promotes a user.

For that process, set `Bootstrap__PlatformAdminEmail` to the email of an
already-registered, active account. On startup `PlatformAdminBootstrapper`
grants it `PlatformAdmin` only if no active `PlatformAdmin` exists yet; it never
creates accounts or passwords. Remove the variable once the admin exists.

Organization and check-in authorization is documented in
[organization-authorization.md](organization-authorization.md).

## Email configuration

The SMTP adapter reads `PasswordResetEmail` configuration. Environment
variables use the standard double-underscore form:

```text
PasswordResetEmail__Host
PasswordResetEmail__Port
PasswordResetEmail__EnableSsl
PasswordResetEmail__UserName
PasswordResetEmail__Password
PasswordResetEmail__FromAddress
PasswordResetEmail__FromName
PasswordResetEmail__ResetUrl
```

`ResetUrl` must be an absolute frontend URL. Secrets belong in environment or
a secret manager, not JSON configuration or source control. Multi-instance
deployments must also share the ASP.NET Core Data Protection key ring so a
reset token generated by one instance can be consumed by another.

## Deferred product decisions

- Avatar storage is deferred because the backlog names the feature but does
  not define whether avatars use `StoredFile`, an external URL, privacy rules,
  upload validation, or lifecycle cleanup.
- Event preferences are deferred because no user-preference entity or category
  selection contract exists yet.
- Auth/admin audit persistence is deferred because the backend has no general
  append-only audit infrastructure. A one-off auth-only audit table was not
  introduced.
