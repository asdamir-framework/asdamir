# Authentication

**Packages:** `Asdamir.Core` (JWT, encryption, contracts), `Asdamir.Web` (Blazor auth state, token propagation)

## Introduction

Asdamir authenticates users with **JSON Web Tokens (JWT)** and supports refresh-token rotation and a second sign-in step (authenticator app, SMS, e-mail, recovery codes). The building blocks live in `Asdamir.Core`; the Blazor-side auth state and bearer-token propagation live in `Asdamir.Web`.

## JWT issuance & validation

`IJwtService` (`Asdamir.Core.Contracts`) issues access tokens and reads claims. Configure it from the `Jwt` section:

```jsonc
// appsettings.json — non-secret defaults; Jwt:Key comes from secrets
"Jwt": {
  "Issuer":   "asdamir-adminconsole-api",
  "Audience": "asdamir-adminconsole-clients",
  "AccessTokenLifetimeMinutes": 15,   // fallback; see DB-driven lifetimes below
  "RefreshTokenLifetimeDays": 14
}
```

> **DB-driven, per-app lifetimes.** When AppManagement issues a token for a managed app
> (`app-login`/`app-refresh`, below) it reads the lifetime from **that app's**
> `dbo.AppConfigurations` (`Jwt:AccessTokenLifetimeMinutes` / `Jwt:RefreshTokenLifetimeDays`,
> AppId-scoped) and passes it to the explicit-lifetime `IssueTokens(user, perms, accessLifetime,
> refreshLifetime)` overload. It is re-read on every login/refresh, so changing it in the DB takes
> effect without a redeploy. The `Jwt:*` config above is only the fallback. See
> [Configuration](configuration.md).

```csharp
// Jwt:Key (>= 64 bytes) is supplied via user-secrets / environment, never appsettings.
public sealed class LoginHandler(IJwtService jwt)
{
    public TokenResult Issue(UserAuth user) => jwt.IssueTokens(user);
}
```

> **Issuer/Audience must match** between the issuing service and every validator. Keep them identical across the API and any client that validates the token.

### Signing keys: symmetric or asymmetric

`JwtKeyMaterial.FromConfiguration` (`Asdamir.Core.Services`) resolves what a host signs with and what it
accepts, from the `Jwt` section. Which settings are present decides the shape:

| Setting | Host role | Signs | Validates |
|---|---|---|---|
| `Jwt:SigningKeyPem` (EC P-256 private key) | the **issuer** | `ES256`, with a `kid` | `ES256` |
| `Jwt:PublicKeyPem` (the issuer's public key) | a **validator** | nothing — it cannot mint a token | `ES256` |
| `Jwt:JwksUrl` (the issuer's key-set URL, https) | a **validator** that follows key rotations | nothing | `ES256`, with keys fetched from the issuer |
| `Jwt:Key` alone (≥ 32 bytes) | issues **and** validates its own tokens | `HS256` | `HS256` |

Use the asymmetric pair whenever the host that validates a token is not the host that issued it: a
symmetric key shared between hosts lets every holder mint any token, including one for a more privileged
audience. `Jwt:Key` alone stays correct for a self-contained app that issues and validates its own tokens.

```csharp
var keys = JwtKeyMaterial.FromConfiguration(builder.Configuration);
builder.Services.AddAuthentication().AddJwtBearer(o =>
{
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = issuer, ValidAudience = audience, ValidateLifetime = true,
    };
    keys.ApplyTo(o.TokenValidationParameters);   // keys + the pinned algorithm list
});
```

- `ApplyTo` pins `ValidAlgorithms` to the algorithms of the keys actually loaded, so a token cannot pick
  its own (`none`, or `HS256` presented against the public key).
- Once an asymmetric key is configured, **`Jwt:Key` is no longer accepted for validation**, even if it is
  still set. `Jwt:AcceptLegacySymmetric=true` re-admits it for a migration window; turn it off when the
  tokens signed with the old key have expired.
- Startup fails on: more than one of the three asymmetric settings, a `Jwt:JwksUrl` that is not an
  absolute https URL, a private key in `Jwt:PublicKeyPem`, a key that is not
  P-256, or the legacy window switched on with no `Jwt:Key`.
- The DB-backed configuration source cannot supply `Jwt:SigningKeyPem`, `Jwt:PublicKeyPem`,
  `Jwt:JwksUrl` or `Jwt:AcceptLegacySymmetric` (they are protected keys, like `Jwt:Key`).

#### Publishing and following keys (JWKS)

An issuer publishes the public half of its signing key as a JSON Web Key Set; `ExportJwks()` returns the
document (never private or symmetric material — a host signing with `Jwt:Key` publishes an empty set):

```csharp
var jwks = keys.ExportJwks();
app.MapGet("/.well-known/jwks.json", () => Results.Content(jwks, "application/json")).AllowAnonymous();
```

A validator sets `Jwt:JwksUrl` to that address instead of copying a PEM. What to expect:

| Situation | Behaviour |
|---|---|
| Normal operation | The key set is fetched on first use, cached, and re-fetched hourly. |
| A token arrives with an unknown `kid` (the issuer rotated) | **That request gets 401** and triggers a re-fetch (at most one every 30 s); the next request is accepted. To rotate without that one 401, publish the new key before signing with it. |
| The issuer has withdrawn a key | It stops being accepted as soon as the set is re-fetched — there is no fallback to the previous set. |
| The issuer cannot be reached, a key set was fetched earlier | The current set keeps working. |
| The issuer cannot be reached, nothing was fetched yet | Every token is refused (401) until a fetch succeeds. |
| The document contains other keys (symmetric, RSA, another curve, a private part, `use` ≠ `sig`) | They are ignored; a document with no usable key counts as a failed fetch. |

`FromConfiguration(configuration, jwksClient)` takes the `HttpClient` used for the fetch — pass one to set
a timeout or, in development, to accept a local certificate.

- **`Jwt:AdditionalPublicKeysPem`** (up to four `PUBLIC KEY` blocks, beside `Jwt:SigningKeyPem` or
  `Jwt:PublicKeyPem`) lists further accepted keys. An issuer also publishes them, which is how a signing
  key is rotated without a failed request: publish the next key first, switch, keep the previous one
  until its tokens have expired — see [Secret rotation](../secret-rotation.md). It is refused beside
  `Jwt:JwksUrl` or a symmetric-only key, and a database config row cannot supply it.
- Generate a pair with [`asdamir secrets new-signing-key`](../cli.md#secrets-new-signing-key). A PEM stored
  on one line with literal `\n` separators (an environment variable) is read as-is.

#### An app's own service key

A Gateway also authenticates *itself* to the control plane — for the central log and the agent-audit
ledger — with a short-lived service token (`AppLogServiceToken`, `AgentAuditServiceToken`). Signed with
the shared `Jwt:Key`, such a token could be produced by any holder of that key for any app. With a
**service key**, it can only speak for the app that owns the key:

- The app generates its own EC P-256 pair (`asdamir secrets new-signing-key`). The private key goes to
  that app's Gateway as **`App:ServiceKeyPem`** (a secret; a database config row cannot supply it). The
  public key is registered with the control plane against the app — on the console's Apps screen, or
  with `PUT /api/admin/apps/{appId}/service-key`.
- `AppServiceKey.FromPem(pem).SigningCredentials` signs ES256, and both `Mint` methods have an overload
  taking those credentials. The two sinks do this for you: set `AppLogForwardOptions.ServiceKeyPem` /
  `AgentAuditOptions.ServiceKeyPem` (`AgentAudit:ServiceKeyPem`) and they stop using the shared key.
- The control plane verifies a service token against the key registered **for the `app_code` the token
  names** — another app's key does not verify it, and neither does the control plane's own key.

| Situation | Behaviour |
|---|---|
| The app has no key registered | Its service tokens under the shared key are accepted, as before. |
| The app has a key registered | Only tokens signed with that key are accepted. A token for this app under the shared key is refused. |
| A token is signed with a key that is not registered for that app | 401. |
| Two keys are registered | Both are accepted — register the new key beside the old one, switch the Gateway, then remove the old one (up to four keys). |
| A key is removed, or the app is deactivated | Its tokens are refused from the next request. |
| `App:ServiceKeyPem` is set but unreadable | The sink sends nothing and reports it; it does **not** fall back to the shared key. |

A service key signs service tokens only: it cannot produce an end-user or an operator token.

#### The orchestration token

When the control plane calls a managed app's `gateway/admin/*` endpoints it presents an **orchestration
token** (`OrchestrationToken`, Core). It signs the token with its own key, so the Gateway verifies it
against the same published keys as a user token — no secret is exchanged and the Gateway stores none.

| Property | Value | Why |
|---|---|---|
| Audience | `Jwt:OrchestrationAudience` (default `asdamir-app-orchestration`) | Not the user audience and not the console audience: no user endpoint and no control-plane endpoint accepts it. |
| `token_use` | `orchestration` | Marks what it is. |
| `app_code` | the one app being called | A Gateway that receives it cannot replay it against another app. |
| `client_id` | `admin-console` by default | The Gateway's `AppMgmtClient` policy authorizes this value (`AdminConsole:ClientId`). |
| Lifetime | 5 minutes | |

The token carries no tenant (`tid`): the control plane belongs to none. Under strict tenancy an endpoint it
calls must be marked `[AllowWithoutTenant]`, or the tenant middleware answers 403 `tenant.unresolved` after
authentication succeeds — see [multi-tenancy](multi-tenancy.md#there-is-no-default-tenant).

A Gateway calls `OrchestrationToken.IsFor(principal, appCode, audience)` for any token carrying
`client_id` and fails authentication when it returns `false`; a generated Gateway does this already.

#### What a generated app is given

`asdamir new app` wires the above for you:

| App | Token validation | Service key |
|---|---|---|
| Commercial (default) | No key of its own. With none of `Jwt:JwksUrl` / `Jwt:PublicKeyPem` / `Jwt:Key` set, the Gateway uses `<AdminConsole:BaseUrl>/.well-known/jwks.json`. | Generated: the private key is in the Gateway's user-secrets (`App:ServiceKeyPem`), the public key in `register_<app>.sql`. |
| Free (`--mode free`) | Its own `Jwt:Key` — it issues and validates its own tokens, and shares the key with nothing. | None: there is no control plane to authenticate to. |

A commercial Gateway therefore holds nothing that can mint a user or operator token. It needs the control
plane to sign with `Jwt:SigningKeyPem`; a control plane still signing with `Jwt:Key` publishes no key and
the Gateway rejects every token.

## Refresh tokens

The management app demonstrates the recommended pattern (see `Asdamir.AdminConsole.Api/Auth`):

- Refresh tokens are **SHA-256 hashed before storage** — the raw token never touches the database.
- **Rotation on use:** every refresh issues a new token and invalidates the old one. The spend is **atomic** — when two requests present the same token at once, exactly one is rotated.
- **Reuse detection:** presenting an already-rotated token revokes the user's entire token tree (theft response) — and, in the management app, ends the access tokens already issued to that person too (`AsdamirVault_293`): whoever holds a copy of the one may hold the other. A spent token of a session that was ended already is only refused, so one old copy cannot end the person's later sessions. The loser of a concurrent race is a second spend like any other and is handled the same way, so a client must serialize its own refreshes (one refresh in flight per session).
- **A session has a maximum lifetime** (Tools 2.22.0, `AsdamirVault_217`). A refresh token is single-use and
  every renewal issues a new one, so without a limit a session that keeps renewing never ends. Each session
  carries the moment of its sign-in; a renewal hands that moment on to the next token, and a renewal is
  refused once the session is older than `Session:MaxLifetimeHours` — the user signs in again. The setting is
  the console's own row (default **12**), a managed app's row read by the control plane (default **720**, 30
  days), or a free-mode app's own row (720). `0` switches the limit off. A refresh token also never expires
  later than its session ends. A token refused for this reason is not revoked: reaching the limit is not a
  sign of a copied token, so the user's other sessions go on. The last access token issued before the limit
  stays valid until it expires (its own lifetime, minutes). Idle sign-out (`Session:IdleSeconds`) is a
  different rule: it ends a session nobody is using; this one ends a session however much it is used.
- **Sign-out ends the session where the tokens are issued** (Tools 2.21.0). A generated app's sign-out — the
  web app's `/logout`, the mobile app's `LogoutAsync` — posts the session's refresh token to
  `gateway/auth/logout`. In a commercial app the Gateway passes it to `app-logout` on the control plane; a
  free-mode Gateway spends it in its own database. The token is spent exactly as a refresh spends it and no
  new one is issued, so a copy of it renews nothing afterwards. The endpoint needs no access token (sign-out
  must work after it expired), accepts only a token of this app, and always answers 204. If the Gateway
  cannot be reached the user is still signed out locally and the failure is logged. An app generated before
  2.21.0 only forgets the tokens on its own side until it is upgraded (`asdamir app doctor` lists it).
- **An ended session is not renewed** (`AsdamirVault_293`). Ending all of a person's sessions writes the moment
  first and revokes the refresh tokens after it; a session that started before that moment is refused at its
  next renewal, also when a renewal running at the same instant stored its new token after the revocation. A
  free-mode Gateway asks the same of its own list of ended sessions.
- **Context binding:** a refresh token is redeemable only where it was issued — a console token at the console refresh endpoint, an app token at that app's `app-refresh`.
- Expiry is checked against `DateTime.UtcNow`.

### Sign-out and forced session end

- `POST api/admin/auth/logout` takes an optional `{ "refreshToken": "…" }` body. **With** it, only that session's refresh token is revoked (the user's other browsers/devices stay signed in); **without** a body, every refresh token of the user is revoked ("sign out everywhere").
- An administrator **resetting a user's password** or **deactivating a user** revokes all of that user's refresh tokens and ends their live console sessions immediately — the account stops working at once rather than when its tokens expire. Re-activating a user grants nothing back; they sign in again.
- A self-service password reset (`reset-password`) and a password change end every session of the user the same way: the refresh tokens are revoked and the access tokens issued before that moment are refused — by the console at once, by a managed app's Gateway within about 30 seconds, by a free-mode Gateway at once. The person signs in again with the new password.
- Changing the password does not clear the count of failed attempts: the password alone is not a completed sign-in, so wrong second-step codes keep counting until a sign-in is finished. In a free-mode app a wrong *current* password counts like a wrong sign-in, and a locked account is refused with the same answer.

## Per-app login (mobile token flow)

Managed apps (web + mobile) don't own users — identity is **central**. Each app's Gateway proxies
credentials to AppManagement, which validates them, checks the user's access to **that** app
(`dbo.UserAppRoles`) and issues an **app-scoped** token (permissions are exactly the user's roles on
that app, never the admin pool):

| Gateway endpoint | → AppManagement | Purpose |
|---|---|---|
| `gateway/auth/login` | `api/admin/auth/app-login` | email + password (+ `App:Code`) → token pair |
| `gateway/auth/twofactor/verify` | `api/admin/auth/app-twofactor/verify` | complete the second step → token pair |
| `gateway/auth/twofactor/send` | `api/admin/auth/app-twofactor/send` | send a code by another accepted route (always 204) |
| `gateway/auth/twofactor/enrol/start`, `…/confirm` | `api/admin/auth/app-twofactor/enrol/start`, `…/confirm` | the set-up a sign-in requires |
| `gateway/security`, `gateway/security/…` | `api/admin/auth/app-security`, `…` | *Account security*: status, set-up, new recovery codes, removal |
| `gateway/auth/refresh` | `api/admin/auth/app-refresh` | rotate the refresh token → fresh app-scoped token pair |
| `gateway/auth/logout` | `api/admin/auth/app-logout` | sign-out: the refresh token is spent and nothing is issued for it (always 204) |
| `gateway/auth/forgot-password` | `api/admin/auth/app-forgot-password` | request a reset link for **this app** (always 200) |
| `gateway/auth/reset-password` | `api/admin/auth/app-reset-password` | set the new password with the link's token |

The Gateway injects the app's `App:Code` so the token is scoped to it.

**Mobile token storage & auto-refresh.** The MAUI app keeps the tokens in **SecureStorage**
(`ITokenStore`), not a cookie. `MobileApiClient` stamps the bearer on every call; on a **401** it calls
`gateway/auth/refresh` once, retries the request, and — if the refresh also fails — clears the tokens
and routes to `/login`. See [Mobile App](../mobile.md).

### A password somebody else set

A password an administrator typed — for a new person or over an old one — is known to two people. It is good for one
sign-in (`AsdamirVault_307`): after the password and the second step the answer carries **no tokens** but a
`passwordChangeToken`, and the sign-in page opens its `/reset-password?first=1` page with it, where the person sets their
own. The token works once and for 15 minutes; the given password is refused as the new one (`password.unchanged`).

| | Asks for an own password |
|---|---|
| Set by an operator on the Users page or by a super admin on a person, or typed for a new account | yes, at the next sign-in — in the console and in every app |
| Chosen by the person: *Change password*, their own row, a mailed reset link | no — and it ends an open request |
| A renewed session, single sign-on | not asked: no password is typed |

An app says that its sign-in page can do this (`passwordChange: true` in `app-login` and `app-twofactor/verify`). One that
does not — generated by Tools 2.58.0 or older, or a phone app — signs the person in as before; the control plane logs a
warning and asks again at the next sign-in that can.

### Resetting a password in a managed app

A commercial app's reset mail names **the app** and its link opens **the app's own** page
(`<App:PublicUrl>/reset-password?token=…`, generated into the Server) — an app's user is never sent to the
management console, where they have no account. `App:PublicUrl` is a setting of the app (App Config; seeded by
`new app` with the Server's development address — set it to the app's real address before it sends mail). With
no usable address (it must be absolute `https`, without user name, query or fragment; `http` only for `localhost`)
**no mail is sent**, a warning in the log names the setting, and nothing is issued; the request still answers 200. The link is good
once and for an hour, a new request ends the previous link, the new password must meet the app's password
policy (a refused password does not use the link up), and a successful reset ends every session of the user.
Only an account that belongs to that app and may sign in to it gets a mail. The super admin can send
the same mail from AppManagement's Users page (it then says that an administrator sent it), or set a password there that is good for one sign-in (above).
Every mail names the app, repeats the link as text, says how long it is valid and what to do if it was not expected.

A Gateway generated before this release relays `forgot-password` to the console's endpoint, whose link opens
the console; it changes with the upgrade (`asdamir app doctor` lists it).

**Free mode** sends no mail and has no reset page. A user changes their own password on `/change-password`; a
forgotten one is replaced in the app's database by a new `PasswordHash` with `ForcePasswordChange = 1`, so that
its owner must choose their own at the next sign-in, followed by `EXEC dbo.User_EndSessions` for that user — see
[the CLI guide](../cli.md#a-free-mode-app-has-no-management-pages-tools-2620).

## Two-factor authentication (2FA)

After the password a sign-in can ask for a **second step**. The step belongs to the *person* — set up once, used
in every app of the installation they may enter — while each *app* decides whether it asks for one and which
kinds it accepts.

**The methods**, strongest first:

| Method | What the person does |
|---|---|
| `totp` | types the six digits an authenticator app shows (Google Authenticator, Microsoft Authenticator, 1Password, …). Nothing is sent, so it works without a phone network |
| `sms` | types a code sent to the phone number on the account |
| `email` | types a code sent to the account's e-mail address. The weakest: offered beside another method, or where an app accepts no authenticator — and **never to an administrator** |
| `recovery` | types one of ten one-time codes given when the authenticator was set up — for the day the phone is lost |

**The settings.** Each app has its own two; an app's rows are read at every sign-in, no restart:

| Setting | Values | Seeded |
|---|---|---|
| `TwoFactor:Required` | `none` — only someone who set one up is asked · `admins` · `all` | `none` |
| `TwoFactor:Methods` | the accepted methods, comma separated | every method |

Two more belong to the **installation** (the console's own settings; in a free-mode app, the app's):

| Setting | Values | Seeded |
|---|---|---|
| `TwoFactor:AdminFloor` | `remind` · `enforce` | `remind` |
| `TwoFactor:Issuer` | the name an authenticator app shows beside the account | `Asdamir` |

**The floor: an app can ask for more than the installation does, never for less.** For an administrator — a super
admin or a holder of the app's `Admin` role (in the console also `AppAdmin`) — an e-mail code is never accepted, the authenticator and the
recovery codes always are, whatever the app's own settings say. And with `TwoFactor:AdminFloor`:

- `remind` (as shipped, also after an upgrade): an administrator without a second step **is let in** and told to set
  one up — in the console by a mark on the *Account security* link, in a generated app by being taken to that page after
  sign-in.
- `enforce`: an administrator without one **cannot enter** before setting one up, on the sign-in page itself.

**No setting locks an administrator out.** Requiring a second step of someone who has none does not refuse them: they
set an authenticator up during the sign-in, and nothing is issued until it is confirmed. (An app that leaves `totp`
out of its methods has no set-up to offer: there, someone with no phone number and no accepted method is refused —
administrators excepted, for whom the authenticator always counts.) `remind` is the shipped
value so that an upgrade changes nobody's sign-in. **`enforce` is safe once every app and every phone app is upgraded**:
the generated web app's sign-in page shows the set-up since Tools 2.56.0, the generated mobile app's since Tools 2.57.0
([how to upgrade it](../mobile.md#upgrading-an-existing-mobile-app)). An earlier one can ask for a code but cannot show
the set-up, so an administrator without a second step could not sign in on it.

**Setting one up** (*Account security*, in the profile menu — in the console the shield in the header; or during a sign-in that requires it): the page shows a QR
picture and the same key as text; the person scans it and types one code, which proves the phone has the key. Until
then the set-up answers nothing. At the next sign-in the page names the application on the phone; the other ways in (a
recovery code, a sent code) stand under the button, after "Can't reach your phone?". Ten recovery codes are then shown **once**. On a phone the set-up opens in the authenticator app of the same phone, or the key is copied. Starting a set-up asks for the current
password; making new recovery codes or removing the authenticator asks for a fresh code (or a recovery code). It cannot
be removed while any app the person uses requires a second step of them.

**Another method is added only by someone who proves the one they have.** A person who already receives codes by SMS or
e-mail types such a code before an authenticator is set up — on *Account security*, and at a sign-in to an app that accepts
only an authenticator: that sign-in sends the code for the set-up alone (`secondStep.proofForEnrolment`), then shows the
set-up, and issues nothing until the authenticator is confirmed. The password by itself never replaces or adds a second step.
Whoever can no longer receive the code needs an administrator's reset.

**Someone lost the phone and the codes:** an administrator resets the second step on the Users page. The
authenticator and the recovery codes are removed, the delivered-code switch goes off, every session of the person
ends, and the reset is in the audit trail. In the console a super admin may reset anyone but themselves, an
operator who manages users may not reset another operator. An operator who manages one app's users may reset only a person who
belongs to that app **alone** — the second step is shared, so resetting it for someone who also uses another app is
the platform administrator's.

**What is guaranteed:**

- A code works **once**. An authenticator code is accepted for its own half minute and one either side, and never
  the same or an older one again — also when two requests carry it at the same moment. A recovery code is spent by
  its use, and compared exactly.
- **Nothing readable is stored**: the authenticator key is encrypted under `Security:EncryptionKey`; recovery codes
  and sent codes are keyed digests. The key leaves the API once, in the answer that shows the QR picture; no status
  answer and no audit entry carries it or a code.
- **A challenge is bound to the sign-in surface that created it** — `console`, or `app:<code>` for a managed app — and
  to nothing else: a code for one can never complete another.
- **A wrong answer counts toward account lockout** exactly like a wrong password — also one given on *Account security* —
  and the counter is cleared only when authentication is complete.
- **Every attempt is decided once.** The wrong answers counted on the challenge and on the account, the code, the recovery
  code and the completed sign-in are settled in one database transaction: guesses sent at the same moment do not get
  past the lock, and a recovery code is not spent by a sign-in that was refused.
- **A changed or reset password, and ending someone's sessions, cancel sign-ins that are waiting for their second step** —
  also one whose password was checked in the instant before the change.
- **A password an app's administrator chose does not leave a second step behind.** What was set up while the account
  carried such a password is removed when the owner takes the account back (a mailed reset link, or a password set by the
  platform administrator); it is audited (`twofactor.removed`, with the reason), and the person is told by e-mail. A
  set-up made before that password stays.
- **An authenticator key that cannot be decrypted is not a wrong code**: `409 auth.second_step_unreadable`, no attempt
  counted, an error in the log and `twofactor.unreadable` in the audit trail. Another accepted method, a recovery code or an
  administrator's reset still opens the way.
- Challenge tokens are CSPRNG values, a challenge accepts a limited number of answers, and a sent code lives **180
  seconds** by default (`Security.Otp.TtlMinutes`, clamped to 30 s – 30 min). A set-up during a sign-in gets ten
  minutes.
- Audited: set-up started and confirmed, removal, new recovery codes, a recovery code used, a reset, a failed step.

**Accounts that had two-step verification before.** The switch on the user with a phone number keeps working: SMS.
Someone with the switch on and nothing deliverable (no phone number, no authenticator) is refused as before —
outside `Development`, where a sent code is logged instead. The SMS text is `TwoFactor:SmsTemplate` (`{0}` = the
code), delivered through the [transactional outbox](outbox.md).

**Single sign-on asks no second step here**: the identity provider decides that, and `TwoFactor:AdminFloor` does not
reach a sign-in it vouched for. Require it at the provider.

**Free mode** has the same step inside the app itself (methods `totp`, `recovery` and `sms`; `sms` is whatever the
app's own `ITwoFactorCodeSender` delivers — see [the CLI guide](../cli.md#asdamir-new-app-free-vs-commercial-mode)).
There the settings are read when the Gateway loads its settings, an administrator is a holder of the role `Admin`,
and nobody resets another person's second step on a page: `EXEC dbo.UserSecondStep_Remove @userId = …` in the
app's database removes it.

**SHA-1 appears in exactly one place.** An authenticator code is HMAC-**SHA1** by its standard (RFC 6238, with RFC
4226): the apps on people's phones reliably support no other variant. HMAC does not rest on collision resistance,
which is what SHA-1 lost. The repository's cryptography gate allows the type in that one file and refuses every
other use.

**The building blocks** (`Asdamir.Core.Authentication.TwoFactor`) are public: `Totp` (generate, compute, verify with
replay protection, the `otpauth://` address), `RecoveryCodes`, `QrCode` (an SVG picture, no external service — the
key never leaves the process), and `SecondStepPolicy` (the settings and the floor).

## Blazor: auth state & token propagation

In a Blazor app, `Asdamir.Web` provides the authentication-state provider and bearer-token propagation:

```csharp
builder.Services.AddSecurityAuthenticationState();
builder.Services.AddSecurityHttpClient();   // attaches the bearer token to outbound API calls
builder.Services.AddSecurityAutoLogout();   // idle/auto-logout + session activity tracking
```

### Signing out an idle user

`AddSecurityAutoLogout` registers the inactivity clock; it runs once a signed-in page renders the tracker:

```razor
<SessionActivityTracker />     @* starts the clock and reports mouse / keyboard / touch activity *@
<SessionWarningDialog />       @* optional: the "you are about to be signed out" prompt *@
```

```csharp
builder.Services.AddSecurityAutoLogout(o =>
{
    o.WarningTime = TimeSpan.FromMinutes(4);   // warn after this long without activity
    o.LogoutTime  = TimeSpan.FromMinutes(5);   // sign out and go to /login after this long
});
```

The tracker loads its own script module from the package (`_content/Asdamir.Web/js/asdamir-session-activity.js`); the host adds no script. Activity is reported at most once a second. If the module cannot be loaded the clock does **not** start — the failure is logged as an error (`Failed to start activity monitoring`) rather than signing out users who are working. **Before Web 2.7.1 this feature did nothing**: the script it called did not exist, so there was no warning and no sign-out. An app that already renders the tracker will start signing idle users out after the upgrade — that is the configured behaviour arriving, so check `LogoutTime` suits you. Apps generated by `asdamir new app` use their own session-timeout component and are not affected.

The AdminConsole stores the access token in an HttpOnly cookie and attaches it as a bearer on outbound API calls via a cookie→bearer handler.

The Blazor host holds **no `Jwt:Key`** (secrets live on the API tier), so it never trusts a claim it reads out of a token it was handed. Before it creates the cookie session it presents the token to the API (`GET api/admin/auth/me`) and builds the cookie principal from the **API's answer**; a rejected token — or an API that cannot be reached — means no session (fail closed). Each cookie session is identified by a random, server-minted session id (the `sid` claim), not by the user id, so two browsers of the same user are independent sessions: each keeps its own rotating refresh token, and signing out of one leaves the other alone. The server-side session map is in-memory and single-node; after a restart it is rebuilt from the cookies.

## One identity, a membership per app

In a commercial installation a person signs in to every app with the same e-mail and password (or the same
organization account), and each app lets them in only if they hold an **active membership** there — see
[Authorization → One identity per person](authorization.md#one-identity-per-person-access-granted-per-app).
Every way in asks the same question: password sign-in, the second step, token renewal, password change,
password reset and single sign-on. A super admin of the console has no shortcut into an app, and an app's
user has none into the console (which asks for a super admin or an active console role, at sign-in and at
every renewal).

- **Refusals do not tell.** "Not a member of this app" answers exactly like a wrong password; the audit trail
  of the app records the real reason and the step it happened at.
- **Single sign-on never creates access.** A person the directory vouches for who has no membership gets the
  no-access message ("You have no access to this application. Ask its administrator to give you access.") —
  the same whether an account with that e-mail exists or not. Nobody is created or given a role by signing in.
- **A password an app's administrator chose opens that app only.** When that person has access to another app or
  to the console, the password step there answers like a wrong password (the trail says "the password was chosen
  by another app's administrator") until the person sets one through a mailed link — "Forgot password" on that
  app's sign-in page, or the link that came with the access — or a platform administrator sets one. Only the
  link proves who owns the mailbox, so changing the password with the current one, or the re-hash at sign-in,
  does not lift it. Single sign-on is not affected. An account has one live link: a newer one replaces it.
- **Lockout and password policy** follow the person: the app's own rules for someone who belongs to that app
  alone, the installation's for anyone with access to more than one app.

## Login failure hygiene

All login failures (unknown email, locked account, wrong password) return the **same opaque response** to avoid username-enumeration. Lockout state is enforced server-side but never disclosed in the response body.

**Password hashes** are PBKDF2-HMAC-SHA512, 210 000 rounds, a fresh 16-byte salt per hash, stored self-describing
as `$pbkdf2-sha512$<rounds>$<salt>$<hash>` (Core 2.9.0). A hash written earlier (`$pbkdf2-sha256$…`) still
verifies and is **rewritten as SHA-512 at the user's next successful sign-in** — console operators, a managed
app's users and a free-mode app's users alike; only the hash changes, so a password change that is due stays due.
While both kinds exist every verification costs one derivation of each, so the time a sign-in takes says nothing
about which kind an account holds (or whether the account exists). A free-mode app generated before Tools 2.33.0
verifies both kinds once it is on Core 2.9.0, but rewrites old hashes only after adding the rehash call and the
`User_RehashPassword` procedure — `asdamir app doctor` lists it.

The anonymous auth endpoints are rate limited per client IP, each in its own bucket, overridable through `RateLimiting:<Bucket>:PermitLimit` / `RateLimiting:<Bucket>:WindowSeconds`:

| Bucket | Endpoints | Default |
|---|---|---|
| `Login` | `login`, `app-login` | 5 per 60 s |
| `TwoFactorSend` | `twofactor/verify`, `twofactor/send`, and the `app-` pair | 3 per 60 s |
| `TwoFactorEnrol` | the set-up steps, at sign-in and on *Account security* | 20 per 60 s |
| `Refresh` | `refresh`, `app-refresh` | 10 per 60 s |
| `ForgotPassword` | `forgot-password` | 5 per 60 s |
| `ResetPassword` | `reset-password` | 5 per 60 s |

## Password policy

`Asdamir.Core.Validation.PasswordPolicy` (Core 2.5.0) holds the rules a **new** password must meet: a
minimum length and four switches — an upper-case letter, a lower-case letter, a digit, a symbol (a
character that is neither a letter, a digit nor white space). It is read by setting name, from wherever the
host keeps its settings:

```csharp
var policy = PasswordPolicy.From(key => configuration[key]);   // Password:MinLength, Password:RequireDigit, …
IReadOnlyList<PasswordRule> failed = policy.Check(newPassword);  // empty = accepted
```

| Setting | Meaning | When absent or unreadable |
|---|---|---|
| `Password:MinLength` | fewest characters, held between 8 and 128 | 8 |
| `Password:RequireUppercase` / `RequireLowercase` / `RequireDigit` / `RequireSymbol` | `true` requires one such character | off |

Check it where a password is **set** (created, reset, changed) — never at sign-in, so tightening the policy
locks nobody out. Characters are counted as Unicode characters and classified by their Unicode category, so
"Ş" is an upper-case letter and an emoji is one character. A setting cannot weaken the policy below 8
characters. The AdminConsole applies it per managed app from the app's own settings. A free-mode app generated by
Tools 2.13.3 or later applies it on change-password from its own `AppConfigurations` rows (seeded with the
values above), after the current password was verified; a refusal is a `422` whose title is the app's
`error.password.<rule>` text in the caller's language (`Accept-Language`).

## Single sign-on (OpenID Connect)

Core 2.13.0 and Web 2.21.0 ship the building blocks for signing in through a company's identity provider —
**Microsoft Entra ID** (Azure AD), **ADFS** in front of an on-premises **Active Directory**, Keycloak, Okta — with
the OpenID Connect authorization code flow and PKCE. The console uses them (AppManagement), and a generated app in
either mode from Tools 2.37.0 (see `docs/cli.md` → *single sign-on*); this section describes the blocks.

**How an app decides.** Two settings an application reads per request, so a change needs no restart:

| Setting | Meaning |
|---|---|
| `Authentication:Mode` | `Forms` (e-mail + password; the default, and what any unknown value means) · `Sso` (only the provider; the password paths refuse) · `Both` |
| `Authentication:Sso:Authority` | The provider's issuer address — `https://login.microsoftonline.com/<tenant-id>/v2.0` (one tenant: the `common` address has no fixed issuer to check), or `https://adfs.example.com/adfs` |
| `Authentication:Sso:ClientId` | The application's id at the provider; also the audience the id_token must carry |
| `Authentication:Sso:ClientSecret` | Its secret there (keep it encrypted); empty for a public client |
| `Authentication:Sso:RedirectUri` | The return address registered at the provider, exactly |
| `Authentication:Sso:Scopes` | Default `openid profile email` |
| `Authentication:Sso:UserClaim` | The claim matched to an account on first sign-in — default `preferred_username`; `upn` or `email`. An address the provider marks `email_verified: false` is not read: it names nobody (a provider that does not send the claim, such as Entra ID, is read as before) |

`SignInModes.Read(configuration)` answers the mode. A mode that asks for single sign-on while the provider is not
fully configured is answered as `Forms`, so a half-filled setting cannot lock everyone out.

**The flow, across the tiers of a layered app.**

1. The browser-facing tier starts the sign-in: `SsoBrowserState.Begin(context)` (Asdamir.Web) creates a
   `SsoChallenge` (state, nonce, PKCE verifier — 256 random bits each) and keeps it in an `HttpOnly`, `Secure`,
   `SameSite=Lax` cookie protected by Data Protection, for ten minutes, named after the application.
2. The tier that holds the provider's settings builds the address the browser is sent to:
   `OidcSignIn.AuthorizeUrlAsync(settings, new SsoAuthorizeRequest(state, nonce, codeChallenge))`. It receives the
   PKCE **challenge** only — the verifier never leaves the browser-facing tier until the code comes back.
3. The provider returns the browser with `code` and `state`. `SsoBrowserState.End(context, state)` gives the
   challenge back once, only when that state is this sign-in's and it has not expired, and removes the cookie.
   A local return address given at the start comes back with it; any other address is dropped.
4. The settings-holding tier completes it: `OidcSignIn.CompleteAsync(settings, code, challenge)` exchanges the code
   (with the verifier and, for a confidential client, the secret) and validates the id_token — the provider's
   signature (ES256 or RS256, keys from its discovery document), issuer, audience, lifetime (two minutes of clock
   skew) and nonce. It answers an `SsoIdentity`: issuer, subject, the user claim, e-mail, name. Link an account by
   **issuer + subject**: a user name or an e-mail can change hands.

**Failures carry a stable key** (`SsoException.Code`) for a localized message: `sso.not_configured`,
`sso.provider_unreachable`, `sso.token_exchange_failed` (the provider's error code is kept, its description is
not), `sso.id_token_invalid`, `sso.nonce_mismatch`, `sso.request_invalid`.

**Provider keys.** The discovery document and keys are cached for 12 hours per authority. A token that names a
key the client does not have (the provider rotated its keys) makes it read them again **before** judging that
token — at most once every 30 seconds, so a stream of forged tokens cannot make it call the provider for each. If
the provider cannot be read, the last keys read stay in use. The authority must be `https`; only a test or a local
provider may set `SsoSettings.RequireHttps = false`.

## Upgrade notes

- **Operators sign in once more after upgrading the AdminConsole.** A console cookie issued before sessions carried a `sid` claim is rejected; the next request lands on the login page.
- **Apply the database migrations before deploying the new API build.** Atomic refresh rotation and context-bound 2FA challenges rely on schema objects the new build calls; a 2FA challenge started by the previous build is not redeemable by the new one (it expires within minutes — the user simply signs in again).
- **An account with the two-step switch on needs a phone number or an authenticator** outside `Development`, or it can no longer sign in.
- **The second step (authenticator, recovery codes)** changes no sign-in by itself: every app starts at `TwoFactor:Required = none` and administrators are reminded, not refused. Apply the migrations before deploying the new API build. Changing `Security:EncryptionKey` must go through `asdamir secrets rotate-key`, or no authenticator set up before works afterwards.

## See also

- [Authorization](authorization.md) · [Web Security](../web-security.md) · [Outbox](outbox.md)
