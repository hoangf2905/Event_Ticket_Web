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
the configured password policy.

Success: `201 Created` with `{ "message", "emailConfirmationRequired": true|false }`.
Duplicate and invalid requests return `400` without confirming that a
particular email already exists.

When email confirmation is required (see [Email confirmation](#email-confirmation-fr07-uc01-6a)),
the account is created with `EmailConfirmed = false` and a confirmation link is
emailed; the user signs in only after opening it. Registering again with the
email of an unconfirmed account is refused until its link has expired
(`TokenLifetime`, 24 h); after that the old account is deleted and replaced.
Confirmed accounts are never replaced.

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

A correct password on an account whose email is not confirmed returns
`403 { "error": { "code": "EMAIL_NOT_CONFIRMED" }, "message" }`. The check runs
only after the password matched, so it reveals nothing to someone who does not
know the password. The login page then offers "Gửi lại email xác nhận".

## Email confirmation (FR07, UC01 6A)

Built like the forgot-password flow below:

- **Token.** 32 random bytes from a CSPRNG, Base64Url (43 chars), stored only as
  a SHA-256 hash in `EmailConfirmationTokens`, valid for `TokenLifetime`
  (24 h), single use. Issuing a new link invalidates the user's earlier ones.
- **Sending.** Registration and resend only put the email on an in-memory queue
  (`ChannelEmailConfirmationRequestQueue`); `EmailConfirmationRequestWorker`
  creates the token and sends `{EmailConfirmation:ConfirmUrl}?token=…` straight
  over SMTP (not through `EmailOutbox`, so the link is never stored). At most
  one link per `ResendCooldown` (60 s) and `MaxTokensPerHour` (5) per account.
  A restart loses queued requests; the user clicks "Gửi lại".
- **Other ways to a confirmed email.** Resetting the password through the
  emailed link also confirms the email (the user proved they own the mailbox).
  Accounts created by a Platform Admin are confirmed. Migration
  `AddEmailConfirmationTokens` marks every account that existed before it as
  confirmed.

### `POST /api/auth/confirm-email`

```json
{ "token": "token-from-the-email-link" }
```

Success: `200 { "message" }`, and the account can sign in. A wrong, expired,
used or superseded token, or an inactive account:
`400 { "error": { "code": "CONFIRM_TOKEN_INVALID" }, "message" }`. The token is
claimed atomically, so two clicks at once succeed only once.

The `/confirm-email` page reads the token once, removes it from the address
bar and sets `<meta name="referrer" content="no-referrer">`, like
`/reset-password`.

### `POST /api/auth/resend-confirmation`

```json
{ "email": "user@example.com" }
```

Always `202 Accepted` with the same message. A link is sent only when the email
belongs to an active, unconfirmed account and the limits above allow it.

### Turning it on and off

```text
EmailConfirmation__Enabled=true                # default true
EmailConfirmation__ConfirmUrl=https://eventgo.example/confirm-email
EmailConfirmation__TokenLifetime=1.00:00:00
EmailConfirmation__ResendCooldown=00:01:00
EmailConfirmation__MaxTokensPerHour=5
```

Confirmation is required only when `Enabled` is true **and** email can be sent:
the `PasswordResetEmail` SMTP settings and `ConfirmUrl` are configured.
Otherwise new accounts are created already confirmed, accounts still waiting
for confirmation can sign in, and the worker logs a Warning at startup, so a
machine without SMTP can still register users.
`ConfirmUrl` follows the `ResetUrl` rule: `https`, plain `http` only in
Development.

### `POST /api/auth/forgot-password`

```json
{
  "email": "user@example.com"
}
```

Success: always `202 Accepted` with
`{ "message": "Nếu tài khoản tồn tại, hướng dẫn đặt lại mật khẩu sẽ được gửi." }`.
Only the email format is validated (`400` when malformed).

Follows the OWASP Forgot Password Cheat Sheet and UC03:

- **Uniform response.** The request only puts the email on an in-memory queue
  (`ChannelPasswordResetRequestQueue`) and returns. A background worker
  (`PasswordResetRequestWorker`) processes requests one at a time: user lookup,
  rate limits, token creation and SMTP delivery happen off the request, so known,
  unknown and inactive accounts look the same in content and timing. If the
  queue is full (`QueueCapacity`) the request is dropped with a Warning log. A
  restart loses pending requests; the user clicks "Gửi lại".
- **No account change.** A request never locks the account, changes its
  password or rotates `SecurityStamp`.
- **Per-account limits** (in addition to the per-IP `auth` rate limit): at most
  one link per `ResendCooldown` (60 s, UC03 3A) and `MaxTokensPerHour` (5) per
  account. Over the limit: nothing is sent, the response is unchanged.
- **Token.** 32 random bytes from a CSPRNG, Base64Url (43 chars), stored only as
  a SHA-256 hash in `PasswordResetTokens`, linked to the user, valid for
  `TokenLifetime` (15 min), single use. Issuing a new token invalidates the
  user's outstanding ones. Rows older than 24 h are pruned on the next request.
- **Link.** `{PasswordResetEmail:ResetUrl}?token=…`, built from configuration
  (never from the `Host` header) and containing no email address. Sent directly
  over SMTP, not through `EmailOutbox`, so the link is never stored. Delivery
  failures are logged with the user id only (UC03 exception 4); the user is not
  told, since that would reveal the account exists.

### `POST /api/auth/reset-password`

```json
{
  "token": "token-from-the-email-link",
  "newPassword": "New!Strong123",
  "confirmPassword": "New!Strong123"
}
```

- Password policy and confirmation are checked first. A weak or mismatched
  password returns `400 { message, errors }` and does **not** consume the token.
- Wrong, expired, used or superseded token, or an inactive account:
  `400 { "error": { "code": "RESET_TOKEN_INVALID" }, "message": "…" }`. The
  frontend offers "Yêu cầu liên kết mới".
- On success, in one transaction: the token is claimed atomically (concurrent
  submissions: only one wins), the user's other tokens are invalidated, the new
  password is hashed, `MustChangePassword` is cleared, lockout is cleared
  (`AccessFailedCount = 0`, `LockoutEnd = null`, the user proved ownership of the
  email), `SecurityStamp` rotates (existing access tokens are rejected) and every
  active refresh token is revoked.
- After commit a "Mật khẩu EventGO đã được thay đổi" notice is queued in
  `EmailOutbox` (no password or token in it).
- The user is not signed in automatically; the frontend returns to `/login`.

The `/reset-password` page reads the token once, removes it from the address
bar (`history.replaceState`) and sets `<meta name="referrer" content="no-referrer">`.
In production the web server should also send `Referrer-Policy: no-referrer`
for `/reset-password`.

Links issued before this change (ASP.NET Identity tokens with `email=` in the
URL) are no longer accepted.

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

## Google and Facebook sign-in

Customers can register or sign in with a real Google or Facebook account. Both
use the OAuth authorization-code redirect flow: the browser leaves for the
provider's own login page, returns to the frontend at
`/auth/callback/{provider}`, and the frontend sends the one-time `code` to the
backend. The backend exchanges the code with the client secret, reads the
provider's user, and issues a normal EventGO session (same body as
`POST /api/auth/login`). No provider SDK runs in the browser.

### `GET /api/auth/external/providers`

Anonymous. Returns only the configured providers. An empty array means the
frontend hides the buttons.

```json
[
  { "provider": "google", "authorizationUrl": "https://accounts.google.com/o/oauth2/v2/auth?client_id=...&redirect_uri=...&response_type=code&scope=openid%20email%20profile&prompt=select_account" },
  { "provider": "facebook", "authorizationUrl": "https://www.facebook.com/v23.0/dialog/oauth?client_id=...&redirect_uri=...&response_type=code&scope=email" }
]
```

The URL has no `state`. The frontend generates a random `state`, stores it in
`sessionStorage`, appends it, and checks it once on return (CSRF protection).

### `POST /api/auth/external/{provider}`

Anonymous, `auth` rate limit. `provider` is `google` or `facebook`.

```json
{ "code": "code returned by the provider" }
```

Success: `200` with `AuthResponse`. Account rules:

| Situation | Result |
|---|---|
| Provider account already linked | Signs in to that account (even if the provider email changed). |
| Email has no EventGO account | Creates a Customer account: email confirmed, no password, linked to the provider. |
| Email exists, provider is Google with a verified email | Links Google to that account and signs in. If the account had never confirmed its email, its password is removed first, so whoever registered the address with a password cannot keep access. |
| Email exists, account is PlatformAdmin, CheckInStaff or still on a temporary password | `409 EXTERNAL_ACCOUNT_EXISTS` (never auto-linked). |
| Email exists, provider is Facebook | `409 EXTERNAL_ACCOUNT_EXISTS`: sign in with the password instead. |
| No email (Facebook account registered by phone) or Google email not verified | `400 EXTERNAL_EMAIL_MISSING`. |
| Code rejected by the provider, network failure, inactive or locked account | `400 EXTERNAL_LOGIN_FAILED`. |
| Unknown or unconfigured provider | `404 EXTERNAL_PROVIDER_UNAVAILABLE`. |

Error bodies follow `{ "error": { "code": "..." }, "message": "..." }`.
Links are stored in the Identity table `AspNetUserLogins` (`LoginProvider` is
`Google` or `Facebook`), so no migration is needed. Codes, tokens and secrets are
never logged.

### Configuration

Put the secrets in user-secrets or environment variables, never in the repo.

| Key | Meaning |
|---|---|
| `ExternalLogin:RedirectBaseUrl` | Frontend callback base, e.g. `http://localhost:5173/auth/callback`. The backend appends `/google` or `/facebook`. Must be HTTPS outside Development. |
| `ExternalLogin:Google:ClientId`, `ExternalLogin:Google:ClientSecret` | Google OAuth client (type "Web application"). |
| `ExternalLogin:Facebook:AppId`, `ExternalLogin:Facebook:AppSecret` | Meta app with the Facebook Login product. |
| `ExternalLogin:Facebook:GraphApiVersion` | Default `v23.0`. |

A provider is enabled only when its id, its secret and `RedirectBaseUrl` are
all set.

Provider setup for local development:

- **Google** (Google Cloud Console → APIs & Services → Credentials): create an
  OAuth client ID of type *Web application*. Add the authorized redirect URI
  `http://localhost:5173/auth/callback/google`. While the consent screen is in
  *Testing*, add the accounts that may sign in as test users.
- **Facebook** (Meta for Developers → Create app → add *Facebook Login*): under
  Facebook Login → Settings, add the valid OAuth redirect URI
  `http://localhost:5173/auth/callback/facebook`. Request the `email`
  permission. While the app is in *Development* mode, only app admins,
  developers and testers can sign in.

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

`ResetUrl` must be an absolute frontend URL using `https`; plain `http` (for
example `http://localhost:5173/reset-password`) is only accepted in the
Development environment. Any other value stops the app at startup
(`OptionsValidationException`). Secrets belong in environment or a secret
manager (user-secrets in development), not JSON configuration or source control.

Gmail works: `Host=smtp.gmail.com`, `Port=587`, `EnableSsl=true`, `UserName` and
`FromAddress` = the Gmail address, `Password` = a 16-character App Password
(requires 2-Step Verification). Port 465 is not supported by `SmtpClient`.
Gmail allows roughly 500 recipients per day.

Password reset limits read the `PasswordReset` section (defaults shown):

```text
PasswordReset__TokenLifetime=00:15:00
PasswordReset__ResendCooldown=00:01:00
PasswordReset__MaxTokensPerHour=5
PasswordReset__QueueCapacity=1000
```

Reset tokens live in the database, so multiple instances can consume each
other's tokens. Each instance has its own in-memory request queue.

## Deferred product decisions

- Avatar storage is deferred because the backlog names the feature but does
  not define whether avatars use `StoredFile`, an external URL, privacy rules,
  upload validation, or lifecycle cleanup.
- Event preferences are deferred because no user-preference entity or category
  selection contract exists yet.
- Auth/admin audit persistence is deferred because the backend has no general
  append-only audit infrastructure. A one-off auth-only audit table was not
  introduced.
