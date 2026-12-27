# Audit Logging

**Packages:** `Asdamir.Core` (contracts, `AuditEntry`), `Asdamir.Web` (audit middleware), `Asdamir.Data` (central delivery for a managed app)

## Introduction

Audit logging records **security-relevant actions** — who did what, to which entity, when, and from where — into a durable audit trail, separate from operational logs. It answers "who changed this order?" months later.

## The audit entry

`IAuditService.LogAsync(AuditEntry entry, …)` persists an immutable record:

```csharp
await audit.LogAsync(new AuditEntry(
    Timestamp:   DateTimeOffset.UtcNow,
    Action:      "Update",
    Entity:      "Order",
    EntityId:    order.Id.ToString(),
    UserId:      currentUser.Id,
    UserName:    currentUser.Name,
    TenantId:    tenant.TenantId,
    Ip:          httpContext.Connection.RemoteIpAddress?.ToString(),
    UserAgent:   httpContext.Request.Headers.UserAgent,
    OldValuesJson: JsonSerializer.Serialize(before),
    NewValuesJson: JsonSerializer.Serialize(after),
    ExtraJson:   null));
```

## Automatic audit middleware

`Asdamir.Web.Security` provides middleware that captures audited requests automatically:

```csharp
app.UseAuditLogging();
```

Configure it via `AuditLoggingOptions`. The middleware caps the request body it reads (it does not buffer unbounded streams) and records authorization decisions (grant/deny) for security review.

## PII safety

Audit records flow through the framework's **recipient masking** and **HTML sanitization** helpers (`Asdamir.Core.Sanitization`) so emails/phone numbers and markup are stored safely.

## A generated app's audit trail

`asdamir new app` gives the Gateway a global action filter (`Audit/Audit.cs`) that records every
state-changing request (`POST` / `PUT` / `PATCH` / `DELETE`): who, what, which target, and the outcome,
written after the action ran. `[AuditAction("orders.approve", "Order")]` names an action; `[SkipAudit]` opts an
endpoint or a controller out. Where the entry goes depends on the app's mode (below).

**The name of an endpoint that does not name itself (Tools 2.18.0+).** The setting `Audit:DefaultActionName`
in the Gateway's `appsettings.json` chooses it:

| Value | Name | Example (`ReportingController.ClosePeriodAsync`, a `POST`) |
|---|---|---|
| `Method` — what a new app is generated with | controller + action method, lower case, words separated by a hyphen, a trailing `Async` dropped | `reporting.close-period` |
| `Verb`, any other value, or absent | controller + HTTP verb | `reporting.post` |

With `Verb`, every same-verb write action of a controller is recorded under one name — approving and
rejecting a proposal are both `proposals.post` — and nothing fails: the entries simply cannot be told apart.
With `Method` they get two names. An app generated before 2.18.0 has no such setting, so it stays on `Verb`
when it takes the current `Audit/Audit.cs`, and **nothing in its trail is renamed**. Setting `Method` there is
a decision: entries written from then on carry the new names, entries already stored keep the old ones, so one
action's history is split across two names and a report filtered by the old name stops finding new entries.
An endpoint with `[AuditAction("…")]` is unaffected either way. The action filter and the refusal middleware
build the name through one rule (`AuditRequest.ActionName`), so a refused request is named as its action
would have been.

Two overloads of one method name still share a name under `Method`. The generated
`AuditTrailTests.No_two_write_endpoints_of_this_app_share_an_audit_action_name` reads the app's endpoint table
and fails on any name two audited write endpoints share, listing them; give one of them an `[AuditAction]`.

**Which route value is the target (Tools 2.17.0+).** The entry's target is read from the route: `id`, else
`code`, else `key`. A route that carries its target under another name — `periods/{periodId}/close`, or a
nested `runs/{runId}/items/{itemId}` where only the endpoint knows which of the two it acts on — names it:

```csharp
[HttpPost("periods/{periodId}/close")]
[AuditAction("reporting.period-close", "ReportingPeriod", TargetRoute = "periodId")]
public async Task<IActionResult> Close(long periodId) { … }
```

Without it such an endpoint is recorded with an empty target: the trail says a period was closed and not
which one. The same value is recorded when the request is refused before the action runs (below). A name the
route does not have leaves the target empty — it never falls back to another route value — and does not
affect the request. An app generated before 2.17.0 gets this by taking the current `Audit/Audit.cs`
(`asdamir app doctor` lists the file as differing).

**A test lists the endpoints that would be recorded without a target (Tools 2.23.1+).**
`Every_audited_write_endpoint_whose_route_carries_a_value_names_its_target` (in the generated
`AuditTrailTests`) reads the app's endpoint table and fails with a list of the write endpoints whose route
has values and whose entry would name none of them: no `id` / `code` / `key`, and no `TargetRoute` — or a
`TargetRoute` the route does not have. A write with no value in its address (a create, a bulk action) is not
listed: there is nothing to name. The test is self-contained; an app generated earlier copies it, together
with its twin that proves the check can fail and the test-only `AuditUntargetedProbeController`.

### Refused requests are recorded too

A filter runs only when the action runs. A request refused **before** its action — not signed in (`401`), not
permitted, or carrying no tenant (`403`) — never reaches it. Those are recorded by a second piece in the same
file, `AuditRefusalMiddleware` (Tools 2.4.1+), registered in `Program.cs` **before**
`UseGlobalExceptionHandling()`:

```csharp
app.UseMiddleware<Orders.Gateway.Audit.AuditRefusalMiddleware>();
app.UseGlobalExceptionHandling();
```

- The entry is labelled like the filter would have labelled it (the request still matched its endpoint), with
  result `failure` and the reason `401 — refused before the action ran: not signed in` or
  `403 — refused before the action ran: not permitted`. A signed-in caller is named; an unsigned one is not.
- It is placed outside the exception handler on purpose. The tenant check refuses by raising an exception that
  the handler turns into `403`; only from outside does the middleware see that status. Moved after
  `UseAuthentication()`, it misses those requests (the generated tests go red if it is moved).
- A request is recorded **once**: the filter marks the requests it took, and the middleware skips them.
- **A read answered `403` is recorded (Tools 2.23.0+)**: a known caller reached for data they may not see.
  The entry names the caller, the endpoint and the target, with result `failure` and the reason
  `403 — a read was refused: not permitted (the same refusal is recorded once in ten minutes)`. The same
  caller refused the same read is recorded **once in ten minutes** — a page that reloads or polls would
  otherwise write an entry per request. Only `GET`; only a request that matched an endpoint.
  `Audit:RecordRefusedReads = false` (the Gateway's configuration) switches it off.
- **Not recorded, on purpose:** a read answered `401` (it names nobody, and every expired session would write
  one per page element — the sign-in entries and the application log cover it), a successful read, and an
  endpoint marked `[SkipAudit]`.
- **Unsigned** refusals are bounded to 20 a minute per address — anyone on the network can send unsigned
  writes, and each would otherwise become an entry. The twentieth says the limit was reached. A signed-in
  user's refusals are never dropped. The bound is in memory, per process.
- **A request the rate limiter turns away (`429`) is recorded once a minute per address** (Tools 2.6.2+), with
  the reason `429 — refused before the action ran: too many requests from this address (recorded once a
  minute)` and the action of the endpoint it was aimed at (`auth.login`, …). The first refusal tells an
  operator that an address is hammering the sign-in; the thousand after it would say nothing new. An endpoint
  marked `[SkipAudit]` (token renewal) stays out.
- **A write rejected by automatic validation (`400`) is recorded (Tools 2.18.0+).** `[ApiController]` answers
  a body that fails validation from its own filter, before the action and before every other action filter,
  so the audit filter's action half never ran and the request left no entry — while a `400` the action itself
  returned was recorded. The filter is now also a result filter that always runs: a state-changing request
  answered by an earlier filter is recorded when that answer is written, once, as a `failure`, under the
  endpoint's own action name and target (`TargetRoute` included), with the reason
  `400 — refused before the action ran: the request was not valid (fields: $.amount, page)`. The reason names
  the refused **fields** — at most ten, plain member paths only — and never a validation message or a
  submitted value: the framework's own message quotes what was sent (`The value '4111…' is not valid for
  page.`). A body bound to a dictionary uses the submitted keys as member names; a key that is not a plain
  path, or carries more than five digits in a row, is counted and not named. Up to Tools 2.17.0 such a request
  was not recorded, described here as deliberate ("nothing was attempted"); for a licensed institution a
  refused attempt to close a period is exactly what the trail is for.
- The same path records a write that any other filter answers before the action (a resource filter's `415`
  for an unsupported media type, a custom filter's refusal): reason `<status> — answered before the action
  ran`. A read is recorded only for the `403` case above.
- **Not recorded:** a request that matched no endpoint (`404` for an unknown address, `405`): there is no
  action to name. A `404` the action returns ("no such record") is recorded like any other answer of an action.
- A write the action (or an inner filter) refuses with `Forbid()` or `Challenge()` is recorded as a failure
  with the reason `403 — not permitted` / `401 — not signed in`. Before Tools 2.4.1 the filter recorded it as
  a **success**: those results carry no status code until they execute, and the filter read the untouched 200.

The console's own API (AppManagement) records a write rejected by automatic validation the same way. An
endpoint of its API without `[AuditAction]` is still named by controller and verb, and a test fails when two
of them share a name.

### What an edit changed, and what left the app (Tools 2.51.0+)

**An edit says what changed.** A generated controller's `Update` reads the row before it changes and hands
both to `AuditNote`:

```csharp
var before = await _service.GetByIdAsync(id, ct);
var ok = await _service.UpdateAsync(dto, ct);
if (ok && before is not null) AuditNote.SetChanged(HttpContext, before, dto);
```

The entry's payload then lists the fields that differ, each with what it was and what it became —
`{ "changed": { "number": { "from": "A-1", "to": "A-2" } } }` — and not the fields that stayed. Compared are
the DTO's simple public properties (text, number, yes/no, date, id, enum). `Id`, the fields the app maintains
by itself (`CreatedAtUtc`, `UpdatedAtUtc`, `CreatedBy`, `UpdatedBy`, `TenantId`, `RowVersion` — a request does
not carry them), lists and nested objects are left out. A save that changed nothing is recorded with an empty
`changed`. An edit endpoint you write by hand makes the same call.

**Keeping a value out of the trail.** In a commercial app an audit entry is delivered to the control plane's
central trail — it leaves the app's own database. Two switches:

- `[AuditHidden]` on a DTO property: the entry still says the field changed, with `***` for both values.
  Use it for what must not be copied elsewhere — a national id, an IBAN, a note about a person.
- `Audit:RecordChangedValues = false` (the Gateway's settings): every field is written that way; the trail
  then says which fields changed and never what they held.

**Exports.** A list is exported in the Server's own process — the rows are already there — so the Gateway
never sees an export. The generated Server registers `ExportObserver` (the grid's `IGridExportObserver`,
see [UI components](../ui-components.md)): each copy, print, CSV, Excel and PDF an `AsdamirGrid` makes is
reported to `POST gateway/audit/exports` and recorded as `data.export` with the page, the way it left, the
number of rows and the column titles, under the signed-in user. The exported content is never written. A
generated page has no export button of its own; the observer covers every grid you give one
(`ShowExport` with a column model). Opening a list or a record is not recorded.

**Naming a target or adding a detail yourself.** `AuditNote.Set(HttpContext, targetId: "...", payload: new { ... })`
in an action replaces the target read from the route and adds a detail object to the entry. Never pass a
secret or a password.

### Sign-in and the other auth actions

Nobody is signed in on a sign-in request, so the filter has no user to record. The generated auth controller
(Tools 2.5.1+) therefore labels each action and names the account it was about:

| Action | Label | User recorded |
|---|---|---|
| `POST gateway/auth/login` | `auth.login` | the e-mail submitted |
| `POST gateway/auth/twofactor/verify` | `auth.twofactor` | free mode: the account, and the method that was answered with; commercial: none here — the control plane records the person |
| `POST gateway/auth/twofactor/enrol/start`, `…/confirm` | `auth.twofactor.enrol-start`, `auth.twofactor.enrol-confirm` | free mode: the account |
| `POST gateway/security/…` | `security.totp-start`, `security.totp-confirm`, `security.totp-remove`, `security.recovery-regenerate` | the signed-in user (commercial: recorded by the control plane as `twofactor.*`) |
| `POST gateway/users/{id}/reset-second-step` | `users.reset-second-step` (free mode; a normal app's is reset in the console and recorded there) | the administrator; the entry names the user |
| `POST gateway/auth/change-password` | `auth.change-password` | the e-mail submitted (commercial) / the signed-in user (free) |
| `POST gateway/auth/forgot-password` | `auth.forgot-password` | the e-mail submitted |
| `POST gateway/auth/logout` | `auth.logout` | the signed-in user when the access token is still valid |
| `POST gateway/auth/refresh` | — not audited (`[SkipAudit]`) | |

An endpoint of your own that is reached before sign-in does the same with one call —
`AuditRequest.NameSubmittedUser(HttpContext, email)` — and must pass an e-mail or user name only, never a
password or a code. Before 2.5.1 all five were `auth.post` with an empty user.

**Adding the spool to an app generated before Tools 2.5.0:** raise `Asdamir.Data` to 2.3.0, add the
`o.SpoolDirectory = …` line shown below to `AddCentralAuditForwarding`, add `audit-spool/` to `.gitignore`,
and give test hosts their own directory (`Audit:SpoolDirectory` → a temporary path).

**Adding it to an app generated before Tools 2.4.1:** copy `AuditRefusalMiddleware`, `UnsignedRefusals` and
`AuditRequest` from a freshly generated app's `Audit/Audit.cs`, take the filter's `Outcome` and the
`http.Items[AuditRequest.RecordedKey] = true;` line from the same file, and add the `UseMiddleware` line above.
The generated `tests/<App>.Gateway.Tests/AuditTrailTests.cs` measures all of it without a database.

### Where the entry is stored

| | Commercial (default) | Free (`--mode free`) |
|---|---|---|
| Stored in | the control plane's central audit trail, under the app's id | the app's own `dbo.AuditLog` |
| Written by | `ICentralAuditWriter` (`Asdamir.Data.Audit`) → `POST api/admin/audit/ingest` | the `AuditLog_Insert` procedure |
| Read at | the console's **Audit Trail** screen | the app's own **Audit Trail** page (`/audit-trail` → `GET gateway/audittrail`, permission `audit.view`; Tools 2.9.0+) |
| Audit objects in the app's database | none | table + two procedures |

**Central delivery** (commercial, Data 2.2.0+) is registered by the generated `Program.cs`:

```csharp
builder.Services.AddCentralAuditForwarding(o =>
{
    o.AppCode = builder.Configuration["App:Code"] ?? "Orders";
    o.ServiceKeyPem = builder.Configuration[AppServiceKey.ConfigurationKey]; // the app's own service key
    o.Issuer = builder.Configuration["Jwt:Issuer"];
    o.Audience = builder.Configuration["Jwt:Audience"];
    o.SpoolDirectory = Path.GetFullPath(                                     // entries wait on disk
        builder.Configuration["Audit:SpoolDirectory"] ?? "audit-spool", builder.Environment.ContentRootPath);
});
builder.Services.AddHttpClient(CentralAuditForwarder.HttpClientName, c => c.BaseAddress = new Uri(adminConsoleApi));
```

What it guarantees, and what it does not:

- A request never waits for the delivery and never fails because of it.
- The app is taken from the **service token** (`token_use=app-audit`), never from the request body, so an app
  can add to its own trail only. A user's token, a log-forwarding token and an agent-audit token are refused.
- A failed delivery is retried, with a growing pause, for as long as the host runs. Every entry carries its
  own id, so a retry cannot store it twice.
- An entry the process gives up on is written to the application log at `Error`, in full, as
  `AUDIT ENTRY NOT DELIVERED …`. With a spool that happens when the spool is full or the control plane refuses
  the entry as malformed. Without one it also happens when the in-memory queue is full (`QueueCapacity`,
  default 5000) or the host stops before the control plane came back (`ShutdownFlush`, default 5 s).
- **Entries wait on disk** (Data 2.3.0+, `SpoolDirectory`; a generated app sets it to `./audit-spool`,
  override with `Audit:SpoolDirectory`). An entry is appended to a file before the request that produced it
  returns, and the file is removed only after the control plane accepted every entry in it. Entries therefore
  survive the process being **killed**, restarted or redeployed during an outage: the next start delivers what
  is on disk, oldest first. A stopping host leaves undelivered entries there instead of writing them to the log.
- What the spool does not cover: the machine losing power in the same instant (a line is flushed to the
  operating system, not forced to the device); a directory that does not outlive the process (a container's
  own filesystem — mount a volume); and a full spool (`SpoolMaxBytes`, default 64 MB), beyond which a new
  entry goes to the log as before. If the disk refuses a write, that entry falls back to the in-memory queue.
- The files hold what the audit trail holds — user names, addresses, targets. The directory and the files are
  created readable by the process's user only, and the generated `.gitignore` excludes the directory.
- Two instances may share one directory: a file is delivered by whichever instance reaches it, and stored
  once. An instance never touches the file another live instance is still writing.
- Without `SpoolDirectory` (an app that calls `AddCentralAuditForwarding` itself and does not set it) the queue
  is in memory, and entries still queued when the process is killed are lost without a log line.

### Moving an existing commercial app to the central trail

An app generated before Tools 2.4.0 writes its trail to its own database, where no console screen reads it.
To move it:

1. Bring the control plane to a release that serves `api/admin/audit/ingest`, and apply its database
   migrations.
2. Raise the app's `Asdamir.Data` to 2.2.0 or later.
3. In the Gateway's `Program.cs`, add the registration above and replace the `IAuditLogStore` registration
   with a store that calls `ICentralAuditWriter.Write(...)` — copy `CentralAuditLogStore` from a freshly
   generated app's `Audit/Audit.cs`.
4. Remove `Controllers/AuditTrailController.cs`. Leave the old `dbo.AuditLog` table in place until its rows
   are no longer needed; nothing writes to it afterwards. Existing rows are not copied to the control plane.

The app needs a way to sign the delivery: its service key (`App:ServiceKeyPem`, with the public half
registered on the control plane) or, on a deployment that still shares one key, `Jwt:Key`.

### Adding the Audit Trail page to an existing free-mode app

An app generated before Tools 2.9.0 records its trail and has nothing that shows it: the only reader was
`gateway/admin/audittrail`, an endpoint for a control plane a free-mode app does not have. To add the page:

1. From a freshly generated free-mode app copy `src/<App>.Gateway/Audit/Audit.cs`,
   `src/<App>.Gateway/Controllers/AuditTrailController.cs`,
   `src/<App>.Server/Components/Pages/AuditTrail.razor` (+ `.razor.css`) and
   `tests/<App>.Gateway.Tests/AuditTrailViewTests.cs` (`asdamir app doctor` lists the framework-owned ones).
2. In the Gateway's `Program.cs`, inside `AddAuthorization`, add
   `opts.AddPolicy("AuditView", p => p.RequireAuthenticatedUser().RequireClaim("perm", "audit.view"));`
3. Add ONE new migration to the app (never edit the applied ones): the `dbo.AuditLog_List` procedure as the
   fresh app's schema migration has it (it now also selects `ErrorMessage AS Reason`), the `Audit.*` and
   `Menu.AuditTrail` text rows from the fresh app's seed migration, and

```sql
IF NOT EXISTS (SELECT 1 FROM dbo.Permissions WHERE Name = N'audit.view')
    INSERT INTO dbo.Permissions (Name, Description) VALUES (N'audit.view', N'Read the audit trail');
DECLARE @perm INT = (SELECT Id FROM dbo.Permissions WHERE Name = N'audit.view');
INSERT INTO dbo.RolePermissions (RoleId, PermissionId)
SELECT r.Id, @perm FROM dbo.Roles r
 WHERE r.Name = N'Admin'
   AND NOT EXISTS (SELECT 1 FROM dbo.RolePermissions rp WHERE rp.RoleId = r.Id AND rp.PermissionId = @perm);
IF NOT EXISTS (SELECT 1 FROM dbo.Menus WHERE Url = N'/audit-trail')
    INSERT INTO dbo.Menus (Name, Description, Icon, Url, [Order], IsActive, IsVisible, PermissionId, CreatedBy)
    VALUES (N'Audit Trail', N'Who changed what, and what was refused', N'history', N'/audit-trail', 90, 1, 1, @perm, N'seed');
```

Users signed in before the migration get the permission at their next sign-in (it travels in the token).

## Viewing the trail

The AdminConsole exposes an **Audit Trail** page with filtering by user, app, action and time window. It shows
the console's own entries and those of every managed app that delivers its trail centrally. The **Reason**
column says why a request failed — for a refused attempt, that it was refused before the action ran. The
console's own API records refused requests the same way as a generated app.

A **free-mode** app has no console: its own **Audit Trail** page (`/audit-trail`, Tools 2.9.0+) shows the same
columns from the app's own table, to users holding `audit.view`.

## See also

- [Authorization](authorization.md) · [Observability](observability.md) · [Web Security](../web-security.md)
