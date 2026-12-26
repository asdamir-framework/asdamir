# Web Security

**Package:** `Asdamir.Web` · **Namespace:** `Asdamir.Web.Security`

## Introduction

`Asdamir.Web` hardens Blazor/HTTP apps with a set of composable middleware and services: a Content-Security-Policy nonce, security headers, request rate limiting, ASP.NET Core Data Protection, route authorization, audit logging and auto-logout.

## Registration

```csharp
builder.Services.AddFrameworkSecurity(builder.Configuration);
...
app.UseSecurityHeaders();   // HSTS, X-Content-Type-Options, frame options, etc.
app.UseCspNonce();          // per-request CSP nonce (no inline-script holes)
app.UseRateLimiting();      // per-key request throttling
app.UseAuditLogging();      // capture audited requests
app.UseNoCache();           // no-store on sensitive responses
```

Add only what you need — each middleware has its own `Use…` extension.

## Building blocks

| Concern | What it provides |
|---|---|
| **CSP nonce** | `ICspNonceProvider` + middleware; pages emit a per-request nonce so scripts are allow-listed without `unsafe-inline` |
| **Security headers** | `SecurityHeadersOptions` — HSTS, `X-Content-Type-Options`, frame/referrer/permissions policies |
| **Rate limiting** | `IRateLimitService` (in-memory **or** DB-backed for scale-out) + `[RateLimit]` attribute + middleware |
| **Data Protection** | `DataProtectionService` — encrypt/decrypt tokens (e.g. email/refresh) with keyed purposes |
| **Route authorization** | blocks unauthorized navigation before render; decisions are cached and audited |
| **Auto-logout** | idle detection + session activity tracking + session-warning dialog |
| **Code analysis** | `AddSecurityAnalysis()` runs static security checks (optionally at startup) |

## CSP nonce example

```razor
<script nonce="@CspNonce.Current">/* allow-listed by the per-request nonce */</script>
```

Apps scaffolded with `asdamir new app` ship this **enforced by default**: the Server wires `UseCspNonce` + a
strict `script-src 'self' 'nonce-…'` policy, and its `App.razor` stamps the per-request nonce on its inline
script. The generated policy also carries `'wasm-unsafe-eval'`, which lets a page compile WebAssembly (the
text-recognition component needs it) and nothing else — it does not permit `eval()`; remove it if the app
does not use that component. Keep page JavaScript out of per-page inline `<script>` blocks (fold it into that one nonced block, or
serve it from `wwwroot` under `script-src 'self'`) so the policy stays clean; likewise self-host fonts rather
than importing them from a CDN.

### One framing intent, one policy header

The generated Server says **no page of this app is shown inside a frame** twice, in agreement:
`X-Frame-Options: DENY` (`AddFrameworkSecurity`'s default) and `frame-ancestors 'none'` in its policy. Blazor's
interactive render mode would add a second `Content-Security-Policy` header of its own (`frame-ancestors
'self'`), so the template switches it off (`AddInteractiveServerRenderMode(o =>
o.ContentSecurityFrameAncestorsPolicy = null)`) — the policy lives in one header (Tools 2.14.0). An app that does
need to frame its own pages sets `XFrameOptionsValue = "SAMEORIGIN"` and `frame-ancestors 'self'` together.

### What the policy stops, measured

With markup already inside a page, a browser test (`HostileInput…E2eTests`) plants an inline script, an `onerror` and an
`onload` handler, a `javascript:` link, a script from another host, a script inside a frame, and a form that posts to
another host. None runs or leaves; a script carrying the page's own nonce, planted the same way, does run. The form is
stopped by **`form-action 'self'`** — `default-src` does not cover forms, so a policy without it lets a planted form
send what a person types to another site. An app generated before it adds it to the policy line in the Server's
`Program.cs`; `asdamir app doctor` lists it. If a page of yours posts a form to another host, name that host there.

### Addresses a caller chooses

- **The address mailed links open** (`App:PublicUrl`) is an absolute `https` address with no user name, query or
  fragment; `http` only for `localhost`. App Config refuses another value; a stored one mails no link, and the log says
  that the setting has to be corrected.
- **Single sign-on** sends the code and the client secret to the endpoints the provider's discovery document names, over
  `https` only, and follows no redirect: configure the provider at its final address.

- **A return address** (`redirectUri` of the language / theme links) is followed only inside the site; anything else
  goes to `/`.
- **A menu entry's address** is a page of the app (`/orders`) or a full `http(s)` address. `javascript:`, `data:` and
  `//host` are refused when the entry is saved: every app's navigation, the mobile one included, renders it as a link.

## The API tier's headers (`UseApiSecurityHeaders`, Core 2.6.0)

An API answers JSON and files, not pages, so it needs no CSP or `X-Frame-Options`. It does need:

```csharp
app.UseTrustedProxies();
app.UseApiSecurityHeaders();          // using Asdamir.Core.Http;
if (!app.Environment.IsDevelopment()) app.UseHsts();
```

- `X-Content-Type-Options: nosniff` on every answer — a body is not run as a type it was not served as.
- `Cache-Control: no-store` on an answer to a **signed-in** request, unless the endpoint set its own
  `Cache-Control` — a list or an exported file holds a user's data, and a cache between caller and API must not
  keep it. Anonymous answers (health, the published key set) keep their own caching.
- Written when the response starts, so refusals and error answers carry them too.

A generated Gateway (Tools 2.14.0) and the console's API call it. An older app adds the three lines after
`UseTrustedProxies()`; `asdamir app doctor` lists them.

## Rate limiting

```csharp
[RateLimit(3, 300)]   // limit, windowSeconds — e.g. ForgotPassword
public async Task<IActionResult> ForgotPassword(...) { ... }
```

A request over budget is short-circuited with **HTTP 429** and a **`Retry-After`** header carrying the limit's window in seconds (the longest a caller can need to wait). The bucket key combines the caller (client IP / authenticated user) with the request **path, normalised** — lower-cased, trailing slashes removed — so `/Api/Login`, `/api/login` and `/api/login/` share one budget instead of each spelling getting its own.

`IRateLimitService` is a fixed-window limiter. The default `InMemoryRateLimitService` is **per-process** —
fine for a single instance, but behind a load balancer each replica counts independently (a brute-force
attacker gets `N × limit`). For **scale-out**, back it with a **shared store** so counters aggregate
across instances. AppManagement does this in Dapper mode: a `SqlRateLimitService` (counters in
`dbo.RateLimitCounters`, atomic via the `dbo.RateLimit_TryAcquire` proc) guards the login, 2FA, token-refresh, forgot-password and reset-password endpoints
so the limit holds across all API instances. Swap the registered `IRateLimitService` to choose per-host
vs. shared.

## Behind a reverse proxy — the client's real address

Behind a reverse proxy or load balancer every request reaches the application from the **proxy's** address.
A per-address rate limit then becomes one bucket shared by everybody, and the audit trail records the proxy.
The proxy passes the real address in `X-Forwarded-For` — but so can any client, and an application that
believes that header from any sender lets a caller choose its own address: a fresh set of sign-in attempts
with every request, and any address it likes in the audit trail.

`Asdamir.Core` 2.1.0 ships the pair that gets this right:

```csharp
builder.Services.AddTrustedProxies(builder.Configuration);   // using Asdamir.Core.Http;
var app = builder.Build();
app.UseTrustedProxies();   // FIRST: before HTTPS redirection, rate limiting, authentication, audit
```

| Setting | Meaning |
|---|---|
| `ReverseProxy:KnownProxies` | The address(es) the application sees the proxy connect **from**. Comma-separated, or a JSON list. |
| `ReverseProxy:KnownNetworks` | Networks whose every address is a trusted proxy, in CIDR form (`10.0.0.0/24`). |
| `ReverseProxy:ForwardLimit` | How many proxies stand in front. Default `1`; 1–10. |

- **With neither list set — the default — nothing changes:** forwarded headers are ignored and the address is
  the connection's. Turning it on is a deployment decision; the application never guesses.
- **Nothing is trusted implicitly.** ASP.NET Core's own defaults trust loopback; these do not. A proxy on the
  same machine is listed like any other (`127.0.0.1`).
- The header is honoured **only** when the request comes from a listed address; from anyone else it is
  ignored. With one proxy in front, only the last entry of `X-Forwarded-For` — the one the proxy itself
  appended — is believed, so a client cannot slip its own in front.
- A value that is not an address or a network, or a limit outside 1–10, **stops the application at startup**.
- Set these in `appsettings` or the environment (`ReverseProxy__KnownProxies=10.0.0.5`). They are read once,
  when the application starts.
- `X-Forwarded-Proto` is honoured under the same rule, so HTTPS redirection and secure cookies behave
  correctly when the proxy terminates TLS.

**Generated apps (Tools 2.7.0+)** call the pair in both tiers — the Gateway and the Server — first in the
pipeline; an app generated earlier adds the two lines by hand (`asdamir app doctor` lists them as missing
wiring). Set `ReverseProxy:KnownProxies` on each tier that sits behind the proxy.

**Generated apps (Tools 2.8.0+)** also pass the user's address from the Server to the Gateway (next section),
and the generated Gateway's `appsettings.json` carries an empty `ReverseProxy:KnownProxies` with the
explanation beside it. **Fill it in** — with the address the Gateway sees the Server connect from — or every
web user is still counted as one address.

### A web UI that calls its API server-side — pass the browser's address on

A web UI built on the framework does not let the browser call the API: the UI host (the Server tier, the
AdminConsole) calls it. The API therefore sees **one** address — the UI host's — for every web user, and
whatever it does per address is done once for everybody: the sign-in limit is a single bucket (a few bad
attempts from anyone lock everyone out), and the audit trail records the UI host. This is so with or without
a reverse proxy.

`Asdamir.Core` 2.2.0 closes it in two halves:

```csharp
// UI host
builder.Services.AddHttpClient("api", c => c.BaseAddress = new Uri(apiUrl))
    .ForwardClientAddress();          // on every client that calls YOUR OWN API — never a third party
...
app.UseTrustedProxies();
app.UseClientAddressForwarding();     // after UseTrustedProxies
```

```text
# API tier — list the UI host as a proxy it believes
ReverseProxy__KnownProxies=<the address the API sees the UI host connect from>
```

- The UI host sends the address **it saw** (`X-Forwarded-For`), inside a request and inside an interactive
  circuit alike. A value the browser claims for itself, or one the calling code set, is never passed on.
- The API believes it only from the listed UI host — the same rule as for any proxy. Until the UI host is
  listed nothing changes, and the API says so: *"A forwarded client address from … was ignored: that address is
  not a listed reverse proxy"* — a warning, once per sender every ten minutes (informational in Development).
- Same machine: list both spellings of loopback, `127.0.0.1,::1`.
- With a reverse proxy in front of the UI host as well, each tier lists the hop in front of it: the UI host
  lists the proxy, the API lists the UI host.

Set `ForwardLimit` to the number of proxies you actually run: too low and you record your own inner proxy;
too high and a client can supply the extra hops itself.

## Data Protection keys (cookies + antiforgery)

Auth cookies and antiforgery tokens are encrypted with ASP.NET **Data Protection** keys. By default
that key ring is per-host and **ephemeral in containers** — every restart silently logs users out and
breaks antiforgery, and separate instances can't read each other's cookies (scale-out). Call
`AddFrameworkDataProtection(builder.Configuration)` on each UI host to fix that:

```jsonc
// appsettings.json (host)
"DataProtection": {
  // Stable name so all instances share one key ring (the default discriminator is the content-root
  // path, which differs per deployment/container and would isolate the keys).
  "ApplicationName": "MyApp",
  // A durable, shared directory — a persistent / mounted volume in production. Empty = the ASP.NET
  // default location (fine for single-host dev). Filesystem keeps this UI-tier-friendly (no DB).
  "KeyPath": "/var/asdamir/dpkeys"
}
```

The generated app's Server and AppManagement's AdminConsole already call it; set `KeyPath` to a shared
volume for restart-safe, multi-instance auth. (To encrypt the keys at rest or use a DB/Redis ring,
swap the provider in `AddFrameworkDataProtection`.)

## Before you go live

A host that runs outside Development expects these from its environment or its `appsettings.Production.json`:

| Setting | Why |
|---|---|
| `AllowedHosts` | The host names you serve, separated by `;` (`orders.example.com`). The shipped `*` answers under any name a request claims; outside Development the host then logs a warning at start. |
| `ReverseProxy:KnownProxies` / `KnownNetworks` | The proxies whose `X-Forwarded-*` headers are believed ([above](#behind-a-reverse-proxy-the-clients-real-address)). Without it every visitor shares one address, and one rate limit. |
| `DataProtection:KeyPath` | A durable folder, or a redeploy signs everyone out ([above](#data-protection-keys-cookies-antiforgery)). |
| `Cors:AllowedOrigins` | Only origins that call the API from a browser; leave it empty when only your own UI host does. |
| Secrets | Environment variables, never a file in the repository ([rotation](secret-rotation.md)). |

HTTPS redirection and HSTS are on outside Development; error answers carry no exception detail and the API description
pages are not served.

## See also

- [Authentication](fundamentals/authentication.md) · [Authorization](fundamentals/authorization.md) · [Audit Logging](fundamentals/audit-logging.md)
