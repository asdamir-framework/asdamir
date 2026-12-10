---
name: asdamir-security
description: Use when working on authentication OR authorization — login/JWT/2FA/refresh, AND permissions/policies/RBAC/guarding endpoints. These go together (you secure an endpoint by validating identity and checking access). Trigger on "login / JWT / 2FA / refresh token / sign-in", "authorize / permission / policy / RBAC / roles", "[Authorize] / AllowAnonymous", "guard this endpoint", "who can access".
---

# Asdamir security (authentication + authorization)

Identity and access control are one concern — securing an endpoint means *both*. Deep reference:
`docs/fundamentals/authentication.md`, `docs/fundamentals/authorization.md` (console-side user, role and
permission administration is done in the commercial AppManagement app).

## Authentication

**Who issues vs who validates**
- **JWTs are issued ONLY by AppManagement** (`IJwtService` in `Asdamir.Core`). Managed-app **Gateways
  validate** them against the keys AppManagement publishes (`Jwt:JwksUrl`, derived from
  `AdminConsole:BaseUrl` in a generated Gateway) + matching `Jwt:Issuer`/`Jwt:Audience`. A Gateway never
  mints tokens — it proxies credentials to AppManagement's auth API.
- **Signing keys go through `JwtKeyMaterial`** (`Asdamir.Core.Services`) — never build a
  `SymmetricSecurityKey` by hand. `Jwt:SigningKeyPem` (issuer, ES256 + `kid`) / `Jwt:PublicKeyPem`
  or `Jwt:JwksUrl` (validators, cannot sign; the URL form follows rotations — AppManagement serves
  `/.well-known/jwks.json`) / `Jwt:Key` alone (HS256, self-contained app). Validation calls
  `keys.ApplyTo(tokenValidationParameters)`, which pins `ValidAlgorithms`. The generated Gateway does
  exactly this (`GatewayProgram.sbn`): commercial = no key of its own, free = its own `Jwt:Key`.
- **Orchestration (AppManagement → an app's `gateway/admin/*`) uses `OrchestrationToken` (Core).**
  AppManagement mints it with its own signing key: own audience (`Jwt:OrchestrationAudience`),
  `token_use=orchestration`, the target app's `app_code`, `client_id`. A Gateway must call
  `OrchestrationToken.IsFor(principal, appCode, audience)` for any `client_id` token and `ctx.Fail` on
  false (the generated one does), and list BOTH audiences in `ValidAudiences`. The pre-2.0
  `client-token` exchange is only a fallback (`Orchestration:LegacyTokenExchange`). The token has NO
  `tid`, so every `gateway/admin/*` controller needs `[AllowWithoutTenant]` (Core) or strict tenancy
  answers 403 `tenant.unresolved` after authentication succeeds.
- **Service tokens (`app-log`, `agent-audit-ingest`) can be signed with the app's OWN key.**
  `AppServiceKey` (`App:ServiceKeyPem`, Core) signs ES256; the public key is registered on the app
  (`PUT api/admin/apps/{appId}/service-key`). AppManagement's `app-service` scheme
  (`AppServiceTokenHandler`) picks the key by the token's `app_code`, so one app's key never verifies a
  token naming another app. Ingest endpoints list `AuthSchemes.AppServiceOrApp` and refuse a shared-key
  token for an app that has a key. A new ingest-style endpoint must do both (list the scheme AND make the
  `IsServiceKeyIdentity` check), or the shared key keeps speaking for every app there.
- **One identity table.** Console operators AND app end-users both live in **`dbo.Users`**: an operator
  sits at `AppId = NULL` and is flagged `IsSuperAdmin`; an app end-user carries that app's `AppId`. There
  are **no `Admin*` tables** — migration 008 split them out, migration 078 folded them back
  (`AdminUsers → Users`, `AdminUserAppRoles → UserAppRoles`) and dropped the `Admin*` set. (The C#
  `IAdminUserStore` abstraction name persists but maps to `dbo.Users` via the `User_*` procs.) No `Ent*`
  table names (legacy).

**Per-app login** — `api/admin/auth/app-login` / `app-twofactor/verify` / `app-refresh` issue **app-scoped**
JWTs whose permissions are the user's role codes **on that app** (`dbo.UserAppRoles`), never the
control-plane "all permissions". The generated Gateway exposes these as `gateway/auth/login` etc. (proxy).

**Free mode** (`new app --mode free`) — a self-contained app has **no control plane**: its **Gateway issues
and validates its own JWT** (`Asdamir.Core` `JwtService`) against the app's **own** `dbo.Users`, with the
login gate "user exists + is active". There is **no forced first-login password change** (retired; the seed
sets `ForcePasswordChange = 0`): a user changes the password from the profile menu, and the
`gateway/auth/change-password` endpoint verifies the current password, then applies the app's **password
policy** (`Password:*` rows in its own `AppConfigurations`, Core `PasswordPolicy`; a refusal is a `422` worded
from `error.password.*` in the caller's language — a wrong current password stays the opaque `400`), sets the
new one and **revokes all refresh tokens**. See `docs/cli.md` → *free vs commercial mode*.

**Refresh tokens** — single-use **rotation with reuse detection** (re-presenting a used token revokes all
of the user's tokens); stored as **SHA-256 hashes** in `dbo.RefreshTokens` (DB-backed in Dapper mode).
Rotation is **atomic** (`dbo.RefreshToken_ValidateAndRotate`, `AsdamirVault_143`): of two concurrent spends
exactly one rotates and **the loser is treated as reuse → revoke-all** — so any client must serialize its
refreshes per session. Tokens are **context-bound** (`console` / `app:<code>`).

**Console session (AdminConsole Blazor host)** — the host holds **no `Jwt:Key`**. `/api/admin-session/establish`
validates the handed-in token by presenting it to the API's `GET api/admin/auth/me` (`AdminTokenValidator.cs`)
and builds the cookie principal from the **API's answer**; no answer → no session (fail closed). **Never
`ReadJwtToken` a caller-supplied token and trust its claims.** `AdminUserSessionStore` is keyed by a random
**`sid`** claim, not `sub`; a cookie without `sid` is rejected (operators re-login once after upgrade). Still
in-memory / single-node.

**Logout / forced end** — `POST api/admin/auth/logout` with `{ refreshToken }` ends that one session; with no
body it revokes all. An admin password reset or user deactivation (`Rbac/UsersController`) revokes the user's
refresh tokens **and** sets the session-revocation cutoff.

**2FA & lifetimes** — 2FA is conditional on `IsTwoFactorEnabled`. A challenge is **bound to its context**
(`console` or `app:<code>`, `AsdamirVault_144`) and redeemable only at that surface's verify endpoint; the
console verify **re-checks the operator gate + lockout**; a **wrong code counts toward lockout**. Outside
Development the code goes out by **SMS via the outbox** (`TwoFactor:SmsTemplate`), so a 2FA user **without a
phone number cannot sign in**. The code is **never stored** — only a keyed digest (HMAC-SHA256, key from
`Security:EncryptionKey`), and one procedure decides each attempt. A **free-mode** app delivers the code
through its own `ITwoFactorCodeSender` (`Auth/TwoFactorCodeSender.cs`); the generated default delivers nothing
and refuses the sign-in. Default code lifetime **180 s** (`Security.Otp.TtlMinutes`). Access/refresh
**lifetimes are DB-driven per app** (`AppConfigurations` → `Jwt:AccessTokenLifetimeMinutes` /
`Jwt:RefreshTokenLifetimeDays`). Mobile keeps tokens in `ITokenStore` (SecureStorage) and auto-refreshes on 401.

**Rate limits** — every anonymous auth endpoint carries `[RateLimitPolicy]` (per IP, own bucket,
`RateLimiting:<Bucket>:PermitLimit`/`WindowSeconds`): Login 5/60, TwoFactorSend 3/60, Refresh 10/60,
**ForgotPassword 5/60, ResetPassword 5/60**. A new anonymous endpoint gets one too.

## Authorization (two-tier RBAC)
1. **Admin-pool** (AppManagement.Api): the admin × app × role matrix `dbo.UserAppRoles`; the
   `OrchestrationAppAccessFilter` enforces it — SuperAdmins reach every app, others only their granted
   apps. **Membership is read-only:** a mutating verb also needs the write permission the action declares
   with **`[RequiresAppPermission("…")]`** (`appconfig.write`, `localization.write`, `outbox.write`,
   `hangfire.write`, `roles.write`, `userapproles.write`; `reports.read` for `reports/run`). A mutating
   action with **no** attribute is **super-admin only** (fail closed — currently error-resolve and menu
   upsert/delete). Use only codes seeded in the admin permission catalogue (literal match → an unseeded
   code is a guaranteed 403). The seeded `AppAdmin` role is read-only. Permissions resolve **through roles**
   (`UserRoles → RolePermissions → Permissions`) — never granted directly to users.
2. **Managed-app** (each Gateway): the end-user's permissions are their role codes on that app (from the
   app-scoped JWT above). Gate UI/actions by those permission claims.

**Wiring** — `AddBasicAuthorization()` / `AddEnterpriseAuthorization()`. A generated Gateway is
**fail-closed**: a `FallbackPolicy` requires auth, so every endpoint needs it unless it carries explicit
`[AllowAnonymous]` (login/health). `gateway/admin/*` orchestration endpoints are guarded by the
**`AppMgmtClient`** policy (callable only by AppManagement's `client_credentials` JWT, matched on
`client_id`). Route authorization blocks unauthorized navigation before render (cached + audited).

## DON'T
- **Don't mint JWTs in a Gateway** — only AppManagement issues; Gateways validate (AppManagement's published keys + issuer/audience).
- **Don't store refresh tokens in plaintext / log raw tokens** — hashed only.
- **Don't grant app permissions from the admin pool** — a managed app's perms come from `UserAppRoles`.
- **Don't grant permissions directly to a user** — assign roles; permissions flow through roles.
- **A refused write is audited — keep both halves.** The audit filter records requests whose action ran;
  `AuditRefusalMiddleware` (in the generated Gateway) records the ones refused first (401/403). It must stay
  registered BEFORE `UseGlobalExceptionHandling()`. When an action or filter refuses, return `Forbid()`/a 403
  result — never a 200 with an error body, which the trail would record as a success.
- **A free-mode app reads its trail on its own page** (`/audit-trail` → `GET gateway/audittrail`, policy
  `AuditView` = permission `audit.view`; Tools 2.9.0+). `gateway/admin/audittrail` takes a service token only.
- **Don't take the security headers out of a generated app.** The Gateway calls `app.UseApiSecurityHeaders()`
  right after `UseTrustedProxies()` (nosniff; `no-store` on signed-in answers — exports hold user data) and
  `UseHsts()` outside Development; the Server's policy says `frame-ancestors 'none'`, matching
  `X-Frame-Options: DENY`, in ONE header (the render mode's own is switched off). Framing an app's own pages is
  a deliberate change of BOTH values, never of one. See `docs/web-security.md`.
- **Don't add `[AllowAnonymous]`** without a comment justifying it (audit-lint / review flags it).
- **Don't open `gateway/admin/*`** beyond the `AppMgmtClient` policy, or bypass `OrchestrationAppAccessFilter`.
- **Don't add a mutating per-app endpoint without `[RequiresAppPermission]`** unless super-admin-only is the intent.
- **Don't build a cookie/session from an unvalidated JWT**, and don't key server-side session state by user id.

Validating the *shape* of a login/sign-in request (required fields, email format) is **input validation →
`asdamir-validation`**, not this skill — this one is the auth *logic* (who issues/validates, RBAC, guarding).

Rotating `Jwt:Key` / encryption keys / client secrets → see the `asdamir-secret-rotation` skill.
