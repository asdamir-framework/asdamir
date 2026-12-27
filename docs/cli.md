# CLI — `Asdamir.Tools`

**Package:** `Asdamir.Tools` · **Command:** `asdamir`

## Introduction

`Asdamir.Tools` is a `dotnet`-based command-line tool that (1) **scaffolds** code following the framework's audited conventions and (2) runs **`audit-lint`**, the static-analysis gate (run it locally before every push; it also runs in CI when CI is enabled).

### Install as a global tool

The packaged command is `asdamir <command>` (formerly `framework`).

```bash
dotnet tool install -g Asdamir.Tools
#   update later:  dotnet tool update -g Asdamir.Tools
```

<!-- published-versions:begin — GENERATED from src/Asdamir.Tools/published-versions.json by
     packaging/sync-published-versions.sh. Do NOT hand-edit: edit the manifest and re-run. -->
| Package | Published on nuget.org | Next (in this repo) |
| --- | --- | --- |
| `Asdamir.Core` | `2.18.0` | — |
| `Asdamir.Data` | `2.12.1` | — |
| `Asdamir.Data.Oracle` | `1.0.2` | — |
| `Asdamir.Payments` | `1.3.3` | — |
| `Asdamir.Tools` | `2.59.1` | `2.60.0` built, pending publish |
| `Asdamir.Web` | `2.25.0` | `2.26.0` built, pending publish |

*A "Next" ahead of the published column is the normal pre-publish state — the version is built here but
not pushed yet. The published column is what a fresh `asdamir new app` pins.*
<!-- published-versions:end -->

## Exit codes — NORMATIVE, and the same model for every command

A third party's script may rely on this section. It is the **single** statement of the contract; a command's
own help text and its `Exit codes:` line below derive from it and may not contradict it.

**The model — two disjoint kinds of code:**

| Kind | Codes | Meaning |
|---|---|---|
| **Result** | `0`, `1`, and for `verify-archive` also `2`–`4` | The command ran and is reporting **what it examined**. Each command owns a small result band starting at `0`; see its own section. |
| **Usage** | **`64`** | The command was **invoked wrongly**, so it examined nothing and is making **no statement at all**. (`EX_USAGE`, sysexits(3).) |
| **Internal** | **`70`** | The tool itself failed unexpectedly. A **bug report**, not a supported outcome. (`EX_SOFTWARE`.) |

**The rule, in one sentence: a result code is possible only when a command handler produced it.** Everything
else — an unknown or mistyped flag, a required option omitted, an option given without its value, a value the
option cannot parse, a stray argument, **and `--help` / `--version`** — exits `64`.

`--help` exiting `64` is deliberate and against the usual convention. It follows from the rule rather than
from taste: `0` is a *claim* (a clean gate, a verified archive), and printing help establishes no such claim,
so it cannot borrow the code. If you script `--help`, treat `64` as its success.

### Side effects follow the same rule

A command that writes or deletes files must leave the filesystem **untouched** when it exits `64`. The two
are separate promises and they came apart: **`asdamir new app` with no name, in a non-interactive shell,
used to scaffold a complete application and exit `0`** — the name prompt fell back to the placeholder
`GeneratedApp` when no console was attached, and `--yes` did the same. A missing name is now a usage error
and nothing is written.

**`--yes` accepts DEFAULTS, not placeholders.** Every other prompted input derives from something (the
projects from the name, the database from the name, the SQL host from `localhost`); the app name derives
from nothing, so there is nothing to accept on your behalf. Pass it explicitly in scripts:
`asdamir new app <Name> --yes`.

**A mistyped option in the name position is reported as a mistyped option.** `asdamir new app --bogus` hands
`--bogus` to the command as the *name*; it now says so, instead of reporting that your capitalisation is
wrong — which sent you to inspect a name that was never the problem.

`3` is a **result**, not a usage error: a scaffolding command exits `3` when it refuses to write into a
non-empty target. The invocation was fine; the command examined the target and declined.

### A step that was attempted and FAILED is a result — `1`, never `0`

The contract above is about invocations that reach no handler. This is the other half, and it was broken in
a quieter way: commands that reached their handler, hit a real failure, **printed it, and exited `0`**.

| Command | What used to exit `0` | Now |
|---|---|---:|
| `audit verify-signatures` | **INVALID signatures found** — the handler returned `1`, but it was bound through a `System.CommandLine` overload that *discards* a returned code, so the gate could not fail | `1` |
| `new entity` | the migration was applied and **failed** ("generation succeeded regardless of the DB step") | `1` |
| `new page` (free mode) | the menu/localization seed apply **failed** | `1` |
| `add field` | the `ALTER TABLE` apply **failed** | `1` |
| `new feature` | any of the above inside it — and it went on to print `✓ Feature … ready.` | the failing step's code; "ready" is not printed |

In every case the files **are** generated; what changed is that the command no longer calls the result a
success. The **soft path is unchanged and still `0`**: no connection resolves (and you did not pass
`--apply`) → files only, with the exact `asdamir db apply …` line printed. `--no-db` is likewise `0` — nothing
was attempted.

**`--apply` now means something** (`new entity`, `new feature`). Applying is the default, so the flag adds
nothing when a connection resolves. What it does is turn the soft path into a **usage error raised before
anything is written**: `--apply` with no resolvable connection exits `64` with nothing on disk. It used to be
parsed, documented as "deprecated — now the default", and never read — a script that said `--apply` ("this
must reach the database") got `0` with nothing applied. `--apply --no-db` together is `64`: they contradict.

**`audit verify-signatures` against a ledger it cannot read** (unreachable server, wrong login, a database
without the ledger) exits **`64`** with *"could not read the ledger … Nothing was verified"*. It examined
nothing, so it is neither a finding (`1` would read as "invalid signatures") nor an internal error (it used to
escape as `70`, "please report it"). **`secrets check-gateways`** follows the same rule for a vault it cannot
read: `64`, so its `1` keeps meaning "a Gateway does not trust the key yet".

**The vault connection can come from the environment.** Commands that work on AsdamirVault — `secrets
rotate-key`, `secrets encrypt-plaintext`, `secrets upgrade-legacy`, `secrets check-gateways`, `localization verify`, `audit
verify-signatures` — read **`ASDAMIR_VAULT_CONNECTION`** when `--connection` is not given (Tools 2.3.0+). A
connection string carries a password; as an argument it is visible in the process list and kept in shell
history, as an environment variable it is neither.

```bash
export ASDAMIR_VAULT_CONNECTION='Server=…;Database=AsdamirVault;User Id=…;Password=…;TrustServerCertificate=True'
export ASDAMIR_ENCRYPTION_KEY='<the deployment's Security:EncryptionKey>'
asdamir secrets encrypt-plaintext            # no secret on the command line
```

`--connection` still wins when both are present. When the connection is taken from the environment the
command says so on standard error (`Connection: from the ASDAMIR_VAULT_CONNECTION environment variable.`),
so a variable left over in a shell cannot choose the database unnoticed. Commands that work on an
application's own database are not covered: `db apply` has its own resolution, and `rollback`, which drops
tables, must be told its target on the command line.

**A mistyped command line never prints argument values.** A token the parser cannot place is reported by
NAME only: `Unrecognized option '--kee'.` (whatever follows `=` or `:` is cut off), `Unrecognized command
'encrypt-everything'.` for a wrong subcommand, and for anything else a count — *"2 further argument(s) could
not be placed and are not shown (they may be values)"*. Before Tools 2.2.1 each such token was echoed in
full, which after an unknown subcommand meant the connection string and the key. Exit `64`, then the help of
the command that was reached.

Every command that has a handler is under this contract, and the test suite derives that list from the real
command tree — `audit verify-signatures` had simply never been added to a hand-kept list, and was the one
command whose exit code was wrong.

### Why the rule is worded positively

Not "these parser errors return 64" but "only a handler may return a result". An enumerated list of today's
parser errors goes blind the moment the parser grows a new pre-handler outcome — which is exactly how the
previous version of this contract went blind, and the failure was silent in the dangerous direction.

### What this replaces — read if you pin an older version

Before **`Asdamir.Tools 1.6.0`**, usage errors that `System.CommandLine` answered *before* the handler ran
leaked into the result band as **`1`**, and the handler's own usage errors used **`2`**:

| Invocation | ≤ 1.5.1 | which meant | ≥ 1.6.0 |
|---|---:|---|---:|
| `audit lint --pth src` (typo) | `1` | **"findings — build fails"** | `64` |
| any gate, required option omitted / no value / stray argument | `1` | **"findings"** | `64` |
| `--version` on a subcommand | `1` | **"findings"** | `64` |
| `--help` | `0` | **"clean"** | `64` |
| `audit seeds --path ""` | `1` + **stack trace** | crash | `64` + one line |
| `db apply` from the wrong folder | `0`/`1` + **stack trace** | crash | `64` + one line |
| any handler-raised bad argument | `2` | bad args | `64` |

So a mistyped audit invocation used to be indistinguishable from a **failing gate**, and `--help` from a
**clean run**. **`2` is no longer produced by any command.** It could not become the single usage code
because in `verify-archive` `2` is a verdict (`DIGEST_MISMATCH`) — the CLI would have needed
"`2` everywhere except one command", and a rule with an exception is the kind that gets misremembered.

**Stack traces are gone from user-facing failures.** In an audit tool they leak absolute paths and internals
a third party did not ask for, and they read as "the product is broken" when the real cause was a mistyped
argument. Errors now print one sentence; `70` says explicitly that it is *not* your invocation.

## Quick start

Scaffold and run your own app end-to-end. This is the **one canonical flow** — the same everywhere.

**Prerequisites:** **.NET 10 SDK** · **SQL Server** on `localhost:1433` (local or Docker).

```bash
# 1) Install the CLI (once)
dotnet tool install -g Asdamir.Tools

# 2) Create your app — runs ANYWHERE; the app is born in the current folder
mkdir my-apps && cd my-apps
asdamir new app DemoApp --mode free       # files + dev secrets + database + migrations; starter admin printed once

# 3) Run it
cd DemoApp && ./restart-demoapp.sh        # → https://localhost:7010 — sign in with the starter admin

# 4) Add a feature — from INSIDE the app folder
asdamir new feature Product --fields "Name:string,Price:decimal,InStock:bool"
./restart-demoapp.sh                      # → Product appears in the nav menu

# 5) Undo the whole app
asdamir rollback app DemoApp
```

> **`asdamir new app` runs anywhere** (the app is created in the current directory). **Every other command —
> `new feature`, `new entity`, `add field`, `rollback` — runs from _inside_ the app folder.** There is no
> `cd src/<App>.Gateway` and no separate `db apply`: `new app` sets up secrets + DB + migrations, and
> `new feature` applies its migration for you — then `./restart-<app>.sh` picks up the change.

`--mode free` (above) is **self-contained** and the fastest way to start. **Commercial mode**
(`--mode commercial`, the default) keeps identity/menus/config centrally in **AppManagement** and needs more
setup — see [free vs commercial mode](#asdamir-new-app-free-vs-commercial-mode).

## Scaffolding

| Command | Generates |
|---|---|
| `new app <Name>` | A full application (Server + Gateway) wired to the framework — including `Properties/launchSettings.json` on fixed dev ports (Gateway `7001` = the Server's `Gateway:BaseUrl`, Server `7010`) so `dotnet run` starts on a known port out of the box instead of the default `:5000`. **`--mode free\|commercial`** (default `commercial`) picks the identity model — see [free vs commercial mode](#asdamir-new-app-free-vs-commercial-mode). **`--billing`** (opt-in, off by default) adds an end-user payment page + billing proxy + seeds — see [billing](#asdamir-new-app-billing). The Gateway ships a global **audit trail** (every state-changing request → `dbo.AuditLog`, in free mode it is the app's own `dbo.AuditLog`, shown on the app's **Audit Trail** page — `/audit-trail`, permission `audit.view`, Tools 2.9.0+; a commercial app's trail is central, on the console) and the Server enforces a **nonce-based Content-Security-Policy** by default — in ONE header, with `frame-ancestors 'none'` matching its `X-Frame-Options: DENY` (Tools 2.14.0+). **API headers (Tools 2.14.0+):** the Gateway calls `app.UseApiSecurityHeaders()` (Asdamir.Core 2.6.0: `nosniff` on every answer, `Cache-Control: no-store` on a signed-in one) and `UseHsts()` outside Development — see [Web Security](web-security.md#the-api-tiers-headers-useapisecurityheaders-core-260). The Server's enforced script policy is `script-src 'self' 'nonce-…' 'wasm-unsafe-eval'` (the last entry permits WebAssembly only, for `AsdamirOcrScanner`; remove it if unused). It registers `ApiComponentLocalizer`, so the framework's own components show the app's language; `--mode free` also seeds their text (tr/en/ru) into the app's own database. **Client settings (Tools 2.5.1+, commercial):** the Gateway serves `gateway/client-settings` by relaying the control plane's answer for the app (its `Session:IdleSeconds` / `Session:CountdownSeconds`); before, the generated Server's call was refused and the app ran on defaults. **Audit spool (Tools 2.5.0+, commercial):** audit entries wait in `./audit-spool` (config `Audit:SpoolDirectory`) until the control plane accepted them, so a killed or redeployed Gateway loses none; the folder is in the generated `.gitignore`. **Audit (Tools 2.4.1+):** besides the action filter, the Gateway carries `AuditRefusalMiddleware`, which records a state-changing request refused before its action ran (401/403), and `tests/<Name>.Gateway.Tests/AuditTrailTests.cs`, which measures it without a database; the test host keeps audit entries in memory. **Audit target (Tools 2.17.0+):** an endpoint whose route does not call its target `id`, `code` or `key` names it with `[AuditAction("…", "…", TargetRoute = "periodId")]`, on success and on refusal alike. **File upload (Tools 2.19.0+):** the app pins Asdamir.Web 2.19.0, whose `AsdamirFileUpload` chooses a file and sends it; `--mode free` seeds its two texts. **Audit names and invalid bodies (Tools 2.18.0+):** an endpoint without `[AuditAction]` is named `<controller>.<action method>` (`reporting.close-period`) — the generated `appsettings.json` sets `Audit:DefaultActionName` to `Method`; an app without the setting keeps `<controller>.<verb>` — and a write `[ApiController]` rejects for an invalid body (`400`) is recorded once as a failure, naming the refused fields and no submitted value. `AuditTrailTests` fails when two audited write endpoints share a name. See [Audit Logging](fundamentals/audit-logging.md#refused-requests-are-recorded-too). |
| `new entity <Name>` | Entity + DTO + repository + service + controller + tests + a create migration + an **idempotent sample-seed migration**. The generated tests (since 1.1.0) cover create/get round-trip, validator rejection, delete, **update round-trip**, **list**, and an **API auth-guard** (`GET` without a token → 401) — all DB-free (in-memory fake repo + `WebApplicationFactory`). The seed migration (since 1.1.1) writes 3 typed sample rows (guarded by `IF NOT EXISTS`, `TenantId='default'`) so the entity's grid is populated after `db apply` instead of empty. Every generated table/column identifier is **`[bracket]`-quoted** (since 1.3.14), so a field named after a T-SQL reserved word (`RowCount`, `Order`, `User`, `Group`, `Key`, …) still produces valid SQL. |
| `new page <Name>` | A Blazor CRUD page (DataGrid + edit dialog + delete confirm) **plus** its localization seed (`localize_<plural>.sql`) and an idempotent, role-based **menu + permission seed** (`seed_menu_<plural>.sql`, AppId-scoped). `--icon` sets the nav icon. See [below](#asdamir-new-page-localization-menu-permission-seeds). |
| `new feature <Name>` | **The one-command path for a complete CRUD feature** — an entity slice (Gateway) + a CRUD page (Server) + the menu/permission & localization seeds, in one go. Runs from the app root and **applies the entity migration automatically** (`--no-db` to skip); `--vault-connection` also applies the AsdamirVault menu/permission seed. See [below](#asdamir-new-feature). |
| `new module <Name>` | A self-registering [module](fundamentals/modules.md) project |
| `new mobile <Name>` | A .NET MAUI **Blazor Hybrid** app — `.Mobile` (Android host) + `.Mobile.Shared` (UI) + `.Mobile.Data` (SQLite) + tests. Login (with distinct failure messages; the whole second step — choice of method, authenticator set-up, recovery codes — Tools 2.57.0+), *Account security*, change password, left nav drawer, dashboard; talks to the app's Gateway. The generated tests cover sign-in, the second step, token renewal and password change against a stand-in Gateway. See [Mobile App](mobile.md). |
| `add field <Name>` | Adds **one column**: patches the entity + DTO and writes + applies an **idempotent** `ALTER TABLE` (`--no-db` to skip). **A partial operation** — the stored procedures, repository, service, validator, page and localization are **not** updated, and until they are the new value is dropped on save. See [below](#asdamir-add-field-a-partial-operation). |

**A generated app starts with its rules written down (Tools 2.16.0).** `new app` writes a `CLAUDE.md` at the
app root and a `.claude/memory/` folder (with a `README.md` that gives the note format). `CLAUDE.md` is read by
Claude Code at the start of every session and by any developer: the two tiers and their addresses, the commands
(build, `./run-tests.sh`, `./restart-<app>.sh`, the four audits, `app doctor`), and the rules an Asdamir app
follows — the UI never touches the database, where management data lives in this app's mode, Asdamir components
before hand-written markup, CSS isolation with no inline `style=`, the theme linked and never copied, no literal
UI text, idempotent and immutable migrations, no secret in the repository, a policy on every endpoint, no
workaround for a framework gap (write it down instead), and a session note in `.claude/memory/` at the end of
every work session. The file is **the app's own** from then on: add the product's domain rules in its last
section. Both are committed; the generated `.gitignore` excludes only `.claude/settings.local.json`.
**An existing app:** `asdamir app doctor` of 2.16.0+ reports a missing `CLAUDE.md` under "NO PROJECT RULES"
(it never compares the file's content). Generate a scratch app with the same name and mode, copy `CLAUDE.md`
and `.claude/memory/README.md`, and keep the rules the app already wrote for itself.

**Generated tests run with no secrets and no database.** `new app` emits a Gateway test project whose host
brings every setting it needs (`SmokeFactory`), so `./run-tests.sh` is green on a fresh clone and on a build
server, in both modes. Besides the health and audit-trail tests it pins the sign-in attempt limit
(`SignInRateLimitTests`: the eleventh request to `gateway/auth/login` within a minute answers 429) and, since
Tools 2.7.0, the reverse-proxy wiring (`TrustedProxyTests`: behind a listed proxy each client has its own
limit; a forwarded address from anyone else is ignored). A commercial app's test host reaches no running
AppManagement (Tools 2.13.0+): its control-plane address is `https://appmanagement.invalid/`, every named HTTP
client answers from a stand-in that records what it was sent, and `AppManagementIsolationTests` pins both —
plus that two test hosts in one process keep their own logs (the generated hosts call `UseSerilog` with
`preserveStaticLogger: true`).

**Every endpoint, every stranger (`AuthorizationMatrixTests`).** A generated Gateway test reads the endpoints from
the running application — yours included, as you add them — and calls each one with no token, another app's token,
an operator's, a service token, and an expired, unsigned or wrongly signed one: all must answer 401. An endpoint
with a permission policy must answer 403 to a signed-in user without that permission, and an anonymous one must be
in the test's `OpenToEveryone` list, so opening something to everyone is a line somebody wrote on purpose.

*An existing app:* copy `tests/<App>.Gateway.Tests/AuthorizationMatrixTests.cs` from a freshly generated app of the
same name and mode, and run the tests. If `Only_the_listed_endpoints_answer_without_a_sign_in` names one of your own
endpoints, either remove its `[AllowAnonymous]` or add it to the list. No other step.

> The verb comes first: **`asdamir new app|entity|page|feature|module|mobile`**, **`asdamir add field`**, **`asdamir rollback`** (the inverse of `new feature`), and **`asdamir rollback app`** (the inverse of `new app` — whole-app teardown).

Generated output uses the framework's templates (`src/Asdamir.Tools/Templates/*.sbn`) and references the `Asdamir.*` packages.

> **Mobile build:** the MAUI app needs `dotnet workload install maui-android` + an Android SDK platform
> (`dotnet build … -t:InstallAndroidDependencies -f net10.0-android -p:AcceptAndroidSDKLicenses=true`),
> then build a **single RID** — `dotnet build … -f net10.0-android -r android-arm64` (a plain multi-RID
> build fails with `NETSDK1047`). Full recipe in [Mobile App → Build & run](mobile.md#build-run).

### Names are identifiers — validated before anything is written

Every name you pass flows, verbatim, into file paths, C# identifiers, SQL object names and shell command
lines. They are therefore restricted to what is safe in all four, and a value that is not is a **usage error
(`64`) with nothing written**:

| Input | Rule |
|---|---|
| app / entity / module name (the positional `<Name>`) | An ASCII letter **A–Z** first, then ASCII letters, digits or `_` — at most 100 characters. No spaces, dots, slashes, quotes or hyphens. |
| field names (`--fields`, `--field`) | The same rule after the first letter is upper-cased (`name:string` → `Name`). `Id`, `TenantId`, `CreatedAtUtc`, `UpdatedAtUtc` are reserved (every entity already has them); a name may not repeat. |
| `--namespace`, `--server-name`, `--api-name` | Dot-separated identifiers of the same shape (`Acme.Orders`). The two project names must differ. |
| `--database` | Letters, digits and `_`; a letter or `_` first. |
| `--db-server` | A host, `host\instance` or `host,port` — no `;` (it is composed into a connection string). |
| `--gateway-url` | An absolute `http(s)` URL. |
| `--admin-email` | One `@`, no whitespace or control characters. An apostrophe is fine (`o'brien@example.com`) — it is SQL-escaped in the generated seed. |
| `--route`, `--icon`, `--policy` (`new page` / `new feature`) | Route: letters, digits, `-`, `_`, `/`. Icon: letters, digits, `-`, `_`. Policy: letters, digits, `.`, `-`, `_`. |

Before this, only the **first character** of the positional name was checked. `asdamir new app
"A/../../x"` wrote outside the output directory, `--database "x;Password=…"` rewrote the connection string,
and `--admin-email o'brien@x.com` produced a registration script that did not parse.

**Field types:** `string`, `int`, `long`, `bool`, `decimal`, `DateTime`, `Guid` — append `?` for nullable.
**`double` / `float` are rejected** with a message pointing at `decimal`: they were accepted and then failed
when the generated page was first opened (the number input rejects binary floating point).

**An entity may not take a framework table's name.** An entity's table is the plural of its name, so
`new entity Invoice` would target `dbo.Invoices` — the billing table of a `--billing` app — and likewise
`Plan`, `Subscription`, `User`, `Role`, `Permission`, `Menu`. Its `CREATE TABLE` is guarded by
`IF OBJECT_ID … IS NULL`, so it would silently adopt the framework's table. Such a name is refused (`64`,
nothing written); pick a domain-specific one (`SalesInvoice`, `PricingPlan`, `Member`). The refused set is
derived from the schema templates the CLI emits, so a table added there is covered automatically.

### `asdamir new app`: free vs commercial mode

`new app` takes **`--mode free|commercial`** (default `commercial`). It picks **where a generated app's
identity, RBAC, menu, localization and config live** — the app's business layering is identical either way
(a Server/UI tier that only ever calls its Gateway/API tier).

| | `--mode commercial` (default) | `--mode free` |
|---|---|---|
| Management data (users, roles, permissions, menus, localization, config) | **Central**, in the AppManagement control plane, scoped by the app's `AppId` | **Local**, in the app's **own** database, single-tenant (the app *is* the tenant) |
| Login / JWT | AppManagement issues the JWT; the Gateway validates it | The **Gateway issues + validates its own JWT** (Asdamir.Core `JwtService`) |
| Gateway auth / menu / localization / client-settings | **Proxy** to AppManagement | **Local** — served straight from the app's own DB |
| Login gate | Per-app role grant (`UserAppRoles`) | "user exists + is active" (single app — no cross-app matrix) |
| Logging | DB structured log + the central cross-app console | File + console (`ILogger`) — no DB log sink |
| Runs standalone? | **No** — needs AppManagement running | **Yes** — fully self-contained; **no control plane** |
| Onboarding | `register_<app>.sql` against the control-plane DB | Emitted as ordinary migrations into the app's own DB — **no register step** |

Commercial is the default and is unchanged; **free** is the self-contained option. In free mode `new app`
emits an extra set of migrations (the management schema/procs + a seed for a starter admin, the Admin role
+ permissions, the Dashboard menu, config and localization) into the app's own `db/migrations`, so a single
`db apply` sets the whole thing up. It does **not** emit `register_<app>.sql` (there is no control plane to
register against), and its onboarding banner reflects the self-contained flow.

**Free quick-start** (verified end-to-end, with AppManagement not running) — **generate → run.** The interactive
`new app` asks for the SQL user + a **masked** password, then does everything to make the app run-ready:
auto-configures the Gateway's dev user-secrets (a CSPRNG `Jwt:Key` — free mode owns its JWT — plus
`Security:EncryptionKey` + `ConnectionStrings:Default`, in **user-secrets, NEVER `appsettings.json`**) **AND
creates the database + applies every migration** (reusing the `db apply --create-database` runner — idempotent).

```bash
asdamir new app MyApp --mode free          # asks SQL user + masked password → secrets + DB created + migrations applied
cd MyApp && ./restart-myapp.sh             # starts both tiers → open the Server, sign in with the starter admin printed by `new app`
```

- **`--no-db`**: scaffold files only — don't touch SQL (offline / CI / review-first). `new app` then prints the
  `asdamir db apply --create-database --migrations db/migrations` line to run when you're ready.
- **Empty password** (defer it): the DB can't be set up (no connection), so it's skipped like `--no-db`, and
  `new app` prints the `ConnectionStrings:Default` + `db apply` lines.
- **DB setup failure** (server unreachable, no rights): the files are still generated — `new app` prints the
  exact `cd <app> && asdamir db apply …` recovery command (never left half-done).
- **`--no-secrets`**: skip the user-secrets auto-config (manage them yourself); combine with `--no-db` for a
  pure files-only scaffold. **`--yes`/CI**: a password only via `--connection-string`; the CSPRNG keys are still
  generated.
- **Commercial mode** is the same, with different keys: the Gateway gets **no `Jwt:Key`**. It only validates
  the tokens AppManagement issued, against the public keys AppManagement publishes at
  `<AdminConsole:BaseUrl>/.well-known/jwks.json`, so there is no key to copy between hosts. Instead `new app`
  generates the app's **own service key**: the private half goes to the Gateway's user-secrets as
  `App:ServiceKeyPem` (it signs the tokens the Gateway presents to AppManagement for central log forwarding),
  the public half is written into `register_<app>.sql`. `Security:EncryptionKey` + `ConnectionStrings:Default`
  + the DB are still auto-set-up, and you also run `register_<app>.sql` against AsdamirVault.

  | Situation | What happens |
  |---|---|
  | AppManagement signs with `Jwt:SigningKeyPem` (ES256) | The Gateway validates its tokens with no key configured. |
  | AppManagement still signs with a shared `Jwt:Key` | It publishes no key, so the Gateway rejects every token: login succeeds, every call after it is a 401. Give AppManagement a signing key (`asdamir secrets new-signing-key`), or set the same `Jwt:Key` on the Gateway (the pre-2.0 mode, used only when it is set). |
  | AppManagement is unreachable when the Gateway starts | No token validates until the first successful key fetch. |
  | AppManagement calls the app's `gateway/admin/*` | The Gateway accepts AppManagement's orchestration token: its own audience (`Jwt:OrchestrationAudience`), `token_use=orchestration`, and **this** app's code. A `client_id` token that is anything else fails authentication. |
  | `--no-secrets` | No service key is generated and none is registered; central log forwarding stays off until you add one (`new app` prints the steps). |
  | `register_<app>.sql` is re-run | A key already registered for the app is left as it is. |
  | `AdminConsole:BaseUrl` is not `https` | The Gateway refuses to start: keys are never fetched over plain http. Pin one key with `Jwt:PublicKeyPem` instead. |

> `asdamir db apply` isn't going away — it's what you run over the app's lifetime (after `new entity`, when a
> teammate clones the repo, in CI, in prod). `new app` just runs it **once** for you at creation.

The starter admin's email + password are printed once by `new app`. Since **1.3.15** there is **no forced
first-login change** in any mode (product decision: no app forces it; every app *offers* it) — sign-in lands
directly on the dashboard, and the printed starter password stays valid until you change it, so **change it
promptly** via the profile menu.

**Self-service password change (BOTH modes, since 1.3.15).** Every generated app's top-right **profile
menu** (avatar/name dropdown; sign-out lives there too) has a **Change Password** item → `/change-password`:
current password + new + confirm. The page posts to the app's own Gateway at
`gateway/auth/change-password` — **free mode** serves it locally from the app's own DB; **commercial mode**
proxies it to AppManagement's `app-change-password` (the credential is central; failures come back as ONE
opaque localized message so accounts can't be probed). On success **every refresh token is revoked** and the
user is signed out to re-authenticate with the new password. A refusal — a wrong current password, or a new
one the app's password policy refuses — is shown in the **page's language**: the page sends its culture as
`Accept-Language`, and a commercial Gateway (Tools 2.13.4+) passes it on to AppManagement on every call it
makes for the user (`Http/ForwardCultureHandler.cs` on the `appmgmt` client — billing's proxy included).
Apps generated earlier get the control plane's default language (Turkish) for these messages; `asdamir app
doctor` lists the file and the two registration lines to add. Add features exactly as in commercial mode with
`asdamir new feature …` (see the free-mode note under it).

**Its own error answers are in the user's language too (Tools 2.53.0).** An unhandled error in the Gateway is
answered with a sentence for its error key (`error.<key>`), read from the app's texts: a commercial app's
Gateway reads them from AppManagement (`Http/CentralErrorTexts.cs` — once per language, kept five minutes),
where the twelve keys the exception handling can name are seeded once for every app; a free-mode app has
them in its own seed. Give a key your own wording by saving it under your app in AppManagement's
Localization screen (free mode: in a migration of your own). An app generated before 2.53.0 answered every
unhandled error with one English sentence — `asdamir app doctor` lists the two steps that fix it (the file,
and its registration in `Program.cs`).

**So are the refusals its controllers return.** `NotFound()`, `Conflict()`, `ValidationProblem(ModelState)`
and the automatic validation answer are worded from the same texts (`builder.Services.AddProblemDetailsTexts()`
in the Gateway's `Program.cs`, both modes): a save with an empty required field shows *"Girilen bilgiler
geçerli değil. Alanları kontrol edip yeniden deneyin."* on a Turkish page, a save of a row somebody else
deleted *"Kaynak bulunamadı"*. Without the call such an answer carries ASP.NET Core's English title ("One or
more validation errors occurred.", "Not Found") in every language — measured in a browser in both modes.
`asdamir app doctor` lists the missing call in an app generated earlier; a free-mode app also needs the six
rows of `error.validation.failed` and `error.error.conflict` in its own `LocalizationResource` (a commercial
app inherits them from the control plane, `AsdamirVault_264`). See
[Error handling](fundamentals/error-handling.md#a-refusal-a-controller-returns-addproblemdetailstexts).

**Which settings a new app starts with (Tools 2.12.0+).** Only ones that are read. A **commercial** app gets
nineteen rows in AsdamirVault under its `AppId` (fourteen before Tools 2.13.1). Fourteen are applied by the
control plane for that app: `Session:IdleSeconds`, `Session:CountdownSeconds`, `Jwt:AccessTokenLifetimeMinutes`,
`Jwt:RefreshTokenLifetimeDays`, the app's own sign-in rules — `Security:MaxLoginAttempts`,
`Security:LockoutMinutes`, `Security.Otp.TtlMinutes`, `Security.Otp.MaxAttempts`, `Security.Otp.CodeLength`
(a rule with no row falls back to the console's own rule; needs a control plane with `AsdamirVault_196`'s
release — an older one ignores the five and applies the console's rule to every app) — and its password
policy, `Password:MinLength` (8) and `Password:RequireUppercase` / `RequireLowercase` / `RequireDigit` /
`RequireSymbol` (false), checked wherever a password of the app is set (needs `AsdamirVault_206`, which also
adds the rows to apps registered earlier). Five are applied by the
app's own Gateway: `RateLimiting:Auth:PermitLimit` / `WindowSeconds`, the sign-in request limit per client
address, and `RateLimiting:Global:Enabled` / `PermitLimit` / `WindowSeconds`, the general limit — see the
next two paragraphs. A **free-mode**
app gets nineteen in its own table (fourteen before Tools 2.13.3): the first four, the three `RateLimiting:Global:*`, `RateLimiting:Auth:PermitLimit` / `WindowSeconds`,
`Security:MaxLoginAttempts`, `Security:LockoutMinutes`, `Security.Otp.TtlMinutes`, `Security.Otp.MaxAttempts`,
`Security.Otp.CodeLength`, and the same five `Password:*` rows, which its Gateway's change-password applies
(a refusal is a `422` worded from the app's own `error.password.*` texts in the page's language). A free-mode
app generated earlier has no `Password:*` rows and keeps the old rule (8 characters); add the rows to its
`AppConfigurations` and the `error.password.*` texts to its `LocalizationResource`, and copy the policy check
(`ChangePassword` and `PasswordRefusalAsync`) from a freshly generated app's `Controllers/AuthController.cs`.
Earlier versions seeded 28 (`App:*`, `Blazor:*`, `Features:*`, `Email:*` and others) that nothing read. On
a control plane with `AsdamirVault_199` the ones without any meaning for an app are removed from apps
registered back then (and kept in `dbo.AppConfigurationsRemoved`); `AsdamirVault_202` removes the last five,
the `Blazor:*` connection settings, the same way — nothing applied them, and they belong to the Server (next
paragraph).

**The Server's connection settings are its own configuration (Tools 2.13.0+, Asdamir.Web 2.11.0+).** The
generated Server calls `.AddAsdamirConnectionSettings(builder.Configuration)` after
`AddInteractiveServerComponents()` and reads, from its own `appsettings.json` / environment (`Blazor__…`):

| Key | ASP.NET Core default | Allowed |
|---|---|---|
| `Blazor:ClientTimeoutSeconds` — longest the server waits for a message from the browser | 30 | 30–3600 |
| `Blazor:KeepAliveIntervalSeconds` — how often the server pings the browser | 15 | 1–15 |
| `Blazor:HandshakeTimeoutSeconds` | 15 | 1–300 |
| `Blazor:JSInteropTimeoutSeconds` — longest a script call in the browser may take | 60 | 1–600 |
| `Blazor:DisconnectedCircuitRetentionMinutes` — how long a lost screen waits for a reconnect | 3 | 1–1440 |

They cannot come from AppManagement: ASP.NET Core builds these options while the Server maps its endpoints,
before it listens, so a value delivered later would never apply. A change takes effect at the next start. An
absent key leaves the default; a value that cannot work stops the Server at startup with a message naming the
key — the browser gives up on a server silent for 30 seconds (so a keep-alive above 15 drops every screen) and
pings every 15 (so a client timeout under 30 drops healthy ones). `Blazor:ClientTimeoutMinutes`, the old row's
name, is refused with the name of its replacement. *An app generated earlier:* add the call (`asdamir app
doctor` lists it as missing wiring) and bump `Asdamir.Web` to 2.11.0.

**A commercial app receives its own settings at startup (Tools 2.11.0+, Asdamir.Data 2.6.0+).** The
generated Gateway asks AppManagement for its rows (`GET api/admin/auth/app-settings`, signed with the app's
service key) once before it serves — it waits up to five seconds — and every five minutes afterwards, and
puts the ones under `AllowedPrefixes` into its configuration, above `appsettings.json` and the environment.
The generated list is `RateLimiting:`; add `"<App>:"` for settings of your own and read them through
`IConfiguration` / `IOptionsMonitor`. A key that decides whom the app trusts (`Jwt:*` key settings, the
service key, connection strings) is never taken; a row saved as a secret is never sent. **When AppManagement
cannot be reached** the app starts on its local values, logs that once and asks again every 30 seconds; it
does not refuse to start, and once it has an answer a later outage keeps that answer. A changed row reaches
the app within five minutes without a restart, and a changed request limit applies to the next request
after that (Tools 2.12.0+: the limit's values are part of the counter's key, so a new value starts a new
count; an app generated by 2.11.x keeps an address's old limit until that address goes quiet).
**An existing app:** `asdamir app doctor` lists the two `AddCentralAppSettings` calls and the pin; copy from
a freshly generated app the `builder.Configuration.AddCentralAppSettings()` line, the
`AddCentralAppSettings` block with its HTTP client, and the whole `AddRateLimiter` block. An older block
reads the two values once and keeps them. How much it misses depends on where it reads them: read before
`AddRateLimiter(...)` is called, the app's row never applies; read inside `AddRateLimiter(rl => …)` but
outside the policy — the body tools generated in 2026-11 — the row in force AT STARTUP applies, and a row
changed afterwards never does until a restart. The generated
`The_limit_set_for_this_app_in_AppManagement_is_the_one_applied` test catches only the first; the second is
caught by `A_limit_changed_in_AppManagement_reaches_the_running_limiter` (Tools 2.12.2+ — copy both tests),
and `asdamir app doctor` of 2.12.2+ reports the old block as missing wiring ("request limits that follow
the app's settings"). On upgrade the app's row wins over a `RateLimiting__Auth__*` environment value.

**The general request limit (Tools 2.12.0+, both modes) is off until you switch it on.** Besides the
sign-in limit, the generated Gateway can limit every endpoint except the health probes:
`RateLimiting:Global:Enabled` = `true`, then `RateLimiting:Global:PermitLimit` requests per
`RateLimiting:Global:WindowSeconds` (600 / 60 as seeded). **Since Tools 2.15.0 it counts a signed-in user as
that user** — the tenant and subject of a token the Gateway validated — and anyone else by address. Before,
it counted every request by address, so an office behind one NAT or VPN address was ONE count (30 people at a
page every 10 s ≈ 1,080 requests a minute against 600) and raising the limit only let one client use the
whole office's share. It therefore runs after `UseAuthentication()`, as its own middleware; the sign-in
limit stays before it. A token the Gateway does not accept (wrong signature, expired) counts as no token: by
address, never as a fresh count. **`ReverseProxy:KnownProxies` still matters** — the sign-in limit, the
anonymous count and the audit trail read the client's address, and a Server not listed there (same machine:
`127.0.0.1,::1`) makes every user arrive from the Server's address. It is a separate switch on purpose: apps
registered before Tools 2.10.1 carry `RateLimiting:Global:PermitLimit` = 120 from the old seed, a number
nobody chose, and it must not turn a limit on by existing. **An existing app:** copy the `AddRateLimiter`
block, the `PartitionedRateLimiter` registration below it, the `app.Use(…)` right after
`app.UseAuthentication()` and the two `RateLimitNumber` / `RateLimitSwitch` functions after `app.Run()` from a
freshly generated Gateway, and the generated `SignInRateLimitTests` (`Two_users_behind_one_address_are_counted_separately`,
`A_token_the_gateway_does_not_accept_is_counted_by_address`). `asdamir app doctor` of 2.15.0+ lists an older
block ("request limits per signed-in user", and the marked value `ctx.User.Identity?.IsAuthenticated == true`).
**A value that is not a number leaves the default (Tools 2.12.5+).** The limiter reads these rows on every
request; a block copied from Tools 2.12.0–2.12.4 reads them with `GetValue`, which throws on `ten` or `yes`, so
one such row makes every endpoint of the app answer 500. Take the `Positive` / `On` helpers from a freshly
generated `Program.cs` and the generated
`A_limit_value_that_is_not_a_number_leaves_the_default_instead_of_failing_every_request` test.

**Settings in free mode (Tools 2.8.4+).** The Gateway reads its own `dbo.AppConfigurations` through the
framework's database configuration source: once before anything binds a value, then every five minutes. To keep
a secret (a payment key, an SMS token) in that table, store it encrypted — the consumer receives the secret
itself:

```bash
asdamir secrets encrypt --value "<the secret>" --key "<this app's Security:EncryptionKey>"   # prints v2:…
```
```sql
UPDATE dbo.AppConfigurations SET [Value] = N'v2:…', IsEncrypted = 1 WHERE [Key] = N'Payment:Paddle:ApiKey';
```

A flagged value that does not decrypt (wrong key, damaged text) is **not applied** and the Gateway log names the
row; a flagged value that is not ciphertext is applied as stored, with a warning. A row can never supply
`Jwt:Key`, `Security:EncryptionKey`, `ConnectionStrings:*` or `Persistence:UseInMemory` — those come from
user-secrets or the environment only, and a row naming one is refused and logged.

*An app generated before 2.8.4* loaded the table with a plain `SELECT`: an encrypted value reached its consumer
as ciphertext, and any row — a signing key included — was applied over user-secrets and the environment. To
bring it up to date, in `src/<Name>.Gateway/Program.cs` replace the block that opens a `SqlConnection` and
calls `AddInMemoryCollection` with

```csharp
var atRestKey = builder.Configuration["Security:EncryptionKey"];
builder.Configuration.AddDatabaseConfiguration(new SqlServerConnectionFactory(dbConnString), o =>
{
    if (!string.IsNullOrWhiteSpace(atRestKey))
        o.Encryption = new Asdamir.Core.Contracts.EncryptionService(builder.Configuration);
});
```

(`using Asdamir.Data.Configuration;`) and, right after `var app = builder.Build();`, add
`app.Configuration.AttachDatabaseConfigurationLogging(app.Services.GetRequiredService<ILoggerFactory>());`.
Before restarting, check the table for a row you relied on that is now refused:
`SELECT [Key] FROM dbo.AppConfigurations WHERE [Key] LIKE N'Jwt:%Key%' OR [Key] LIKE N'ConnectionStrings:%' OR [Key] = N'Security:EncryptionKey'`
— move any such value to user-secrets or the environment.

**Two-factor sign-in in free mode (Tools 2.8.3+; the authenticator app and recovery codes are in
[The second sign-in step](#asdamir-new-app-the-second-sign-in-step)).** This part is the *sent* code, method `sms`:
a user with `IsTwoFactorEnabled = 1` gets a challenge after the password step. The six-digit code is **never stored**: `dbo.TwoFactorCodes.Code` holds a keyed digest of it
(64 hex characters; the key is derived from `Security:EncryptionKey` and never reaches the database), and
`dbo.TwoFactorChallenge_Redeem` decides each attempt in one statement — a match spends the challenge, anything
else spends one of its attempts. The code leaves the app in exactly one place,
`src/<Name>.Gateway/Auth/TwoFactorCodeSender.cs`:

```csharp
public sealed class SmsTwoFactorCodeSender(ISmsGateway sms) : ITwoFactorCodeSender   // your transport
{
    public async Task<bool> SendAsync(UserAuth user, string code, TimeSpan validFor, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(user.PhoneNumber)) return false;        // refused: nobody could answer it
        await sms.SendAsync(user.PhoneNumber, $"Your code: {code}", ct);  // never log the code
        return true;
    }
}
// Program.cs — replace the generated registration:
builder.Services.AddScoped<ITwoFactorCodeSender, SmsTwoFactorCodeSender>();
```

Free mode ships no SMS or mail transport, so the generated `UnconfiguredTwoFactorCodeSender` delivers nothing:
until you register your own, a two-factor user is refused at sign-in (same opaque answer as a wrong password)
and the Gateway log says a sender is missing. Changing `Security:EncryptionKey` only invalidates the challenges
open at that moment.

**The code's length is the app's setting (Tools 2.12.5+).** `Security.Otp.CodeLength` (seeded `6`) sets the
digits, 4–9; leading zeros are kept, so every value of that length is a possible code. The sign-in settings —
`Security:MaxLoginAttempts` (1–100), `Security:LockoutMinutes` (1–1440), `Security.Otp.TtlMinutes` (1–30),
`Security.Otp.MaxAttempts` (1–10) and the code length — are read the way AppManagement reads a commercial
app's: a value that is not a positive number leaves the default, one outside its range is brought to the edge.
(Before, the code was always six digits and a value that was not a number failed every sign-in.) The settings
are seeded with their type code (`1` number, `2` true/false) instead of the word `string`. *An app generated
earlier:* copy `Controllers/AuthController.cs` and `tests/<Name>.Gateway.Tests/TwoFactorSignInTests.cs` from a
freshly generated app and add the row in ONE new migration:

```sql
IF NOT EXISTS (SELECT 1 FROM dbo.AppConfigurations WHERE [Key] = N'Security.Otp.CodeLength')
    INSERT INTO dbo.AppConfigurations ([Key], [Value], Category, ValueType, IsSecret, CreatedBy, UpdatedBy)
    VALUES (N'Security.Otp.CodeLength', N'6', N'Security', N'1', 0, N'migration', N'migration');
```

**An inactive row does not apply (Tools 2.12.6+).** A row with `IsActive = 0` is left out everywhere in the
Gateway: the session answer (`gateway/client-settings`) read the table through `dbo.AppConfiguration_GetAll`,
which returned every row, while the sign-in rules and the rest of the Gateway (the framework's configuration
source) read active rows only. *An app generated earlier:* restate the procedure in ONE new migration:

```sql
CREATE OR ALTER PROCEDURE [dbo].[AppConfiguration_GetAll]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, [Key], Value, IsActive, IsEncrypted, Category, Description,
           CreatedAt, UpdatedAtUtc AS UpdatedAt, CreatedBy, UpdatedBy
      FROM dbo.AppConfigurations
     WHERE IsActive = 1
     ORDER BY [Key];
END
```

(A commercial app needs nothing: the control plane applies the same rule to its rows.)

The same release makes **refresh-token rotation** one statement (`dbo.RefreshToken_ValidateAndRotate`): of two
requests presenting the same refresh token, exactly one gets a new pair, and a token presented again after it
was spent revokes every token of that user.

*An app generated before 2.8.3* stored the code itself and counted a wrong attempt in a second call. It also rotated a refresh token in three calls. To bring
it up to date: copy `Auth/TwoFactorCodeSender.cs`, `Auth/FreeIdentityRepository.cs`,
`Controllers/AuthController.cs` and `tests/<Name>.Gateway.Tests/TwoFactorSignInTests.cs` from a freshly
generated app (`asdamir app doctor` lists them), add the `ITwoFactorCodeSender` registration to `Program.cs`,
and add ONE new migration to the app (never edit the applied ones):

```sql
ALTER TABLE dbo.TwoFactorCodes ALTER COLUMN [Code] NVARCHAR(64) NOT NULL;
UPDATE dbo.TwoFactorCodes SET [Code] = N'', IsUsed = 1 WHERE LEN([Code]) <> 64;   -- no readable code stays at rest
DROP PROCEDURE IF EXISTS dbo.TwoFactorChallenge_Verify;
DROP PROCEDURE IF EXISTS dbo.TwoFactorChallenge_DecrementAttempt;
DROP PROCEDURE IF EXISTS dbo.RefreshToken_GetActiveByHash;
DROP PROCEDURE IF EXISTS dbo.RefreshToken_RevokeById;
DROP PROCEDURE IF EXISTS dbo.RefreshToken_GetReusedUser;
GO
-- then TwoFactorChallenge_Create, TwoFactorChallenge_Redeem and RefreshToken_ValidateAndRotate, copied from the fresh app's
-- db/migrations/V…__freemode_management_procs.sql
```

**Session lifetime — a restart (or a delete + re-create) ends every session.** The generated Server ties
each auth cookie to a **server-side session registry** (`Auth/AppUserSessionStore.cs`, an in-memory
singleton): sign-in registers a session and puts its random id in the cookie (`sid`), sign-out removes it,
and `OnValidatePrincipal` rejects any cookie whose session is not in the registry. Because the registry is
in-memory, **restarting the app (or tearing it down and re-creating it under the same name) clears it →
every outstanding cookie is rejected until the user signs in again**. This closes a subtle gap: Data
Protection keys persist outside the app folder (`~/.aspnet/DataProtection-Keys/`, keyed by
`DataProtection:ApplicationName`), so without the registry a self-contained cookie would still decrypt after
a re-create and land on the dashboard with no login.

- **One session per sign-in, not per user.** The registry used to be keyed by the user (`sub`), which made a
  user's two browsers a single entry: signing out in one ended the other, and signing **in** again anywhere
  re-validated a cookie that had been signed out. Each sign-in now has its own id.
- **A password change ends every session of that user** — the page removes all of them from the registry
  (the Gateway has already revoked every refresh token), not just the browser it was made from.
- **The Gateway access token is renewed, not frozen into the cookie.** The token expires long before the
  cookie does; it used to be copied into the cookie at sign-in and never refreshed, so about an hour after
  signing in every CRUD call answered `401` while the cookie session still looked valid. The tokens now live
  in the session registry, and the Server's `AuthenticationStateProvider`
  (`Auth/GatewayTokenAuthenticationStateProvider.cs`) hands pages a **current** `access_token` claim, renewing
  it through `gateway/auth/refresh` shortly before it expires — **single-flight per session**, because a
  refresh token is single-use. When the Gateway refuses the renewal (refresh token expired or revoked) the
  session is ended and pages send the browser to `/logout`. The cookie now lasts as long as the session can be
  renewed, capped at 8 hours (sliding); the `asd_access_token` cookie is no longer issued.
- **The idle timeout signs out.** The inactivity dialog used to navigate to `/login` when the countdown ran
  out — leaving the cookie and the server session valid, one Back-button press from a live dashboard. It now
  goes to `/logout`. Its text is DB-backed (`App.Session.Title|Body|SignOut|Stay`, seeded in tr-TR / en-US /
  ru-RU by `register_<app>.sql` / the free-mode management seed) instead of hardcoded English. Since Tools
  2.14.3 a user leaving the page while the dialog reads its settings is no longer logged as a circuit failure
  (`Components/Layout/SessionTimeout.razor` catches `JSDisconnectedException` around `asdIdle.start`; an app
  generated earlier adds the same `try`/`catch` by hand).
- *Single instance:* the registry is in-memory, so a scale-out deployment needs a shared store — the same
  caveat as `DataProtection:KeyPath`.

- **The idle and countdown values are the app's own, in both modes (Tools 2.5.1+).** The dialog reads
  `gateway/client-settings`. A free-mode Gateway serves it from the app's own `AppConfigurations`; a commercial
  Gateway relays the control plane's answer for the app (`Session:IdleSeconds` / `Session:CountdownSeconds` under
  the app in App Config). Until 2.5.1 the commercial Gateway had no such route — a gap this section used to
  list — so the request failed and the built-in defaults applied (5 minutes idle, 30 seconds countdown).
- **The session cookie is the app's own: `asd_session_<app>` (Tools 2.5.2+).** A browser keeps cookies per
  HOST, not per port or path. With the default name every Asdamir app reachable under one host name — the
  console and two apps on `localhost`, or two apps behind one production host — shared a single session
  cookie, and signing in to one silently signed the user out of the others: the next click landed on the
  login page with no warning. Upgrading an app to the new name signs its users out once.
- **A user's own sign-out ends that session's access token (commercial; Tools 2.55.0+, with the Asdamir.Data
  release published beside it and a control plane with `AsdamirVault_276`).** Signing out revoked the refresh
  token and nothing else: the access token the browser held was accepted by the Gateway until it ran out —
  15 minutes by default. A session now has an id (the token's `sid` claim); AppManagement lists the app's
  signed-out sessions in the answer the Gateway already asks for, and the Gateway refuses a token whose
  session is on it (`ISessionCutoffs.IsSessionEnded`), within `Sessions:CutoffPollSeconds`. Only that session
  ends: the same user's other devices stay signed in. Free mode is unchanged (its sign-out revokes the
  refresh token; the access token runs out). **An existing app:** in the Gateway's `Program.cs`, beside the
  `IsEnded(` check in `OnTokenValidated`, add the `else if (…IsSessionEnded(…))` branch from a freshly
  generated app, and raise the `Asdamir.Data` pin; `asdamir app doctor` lists the missing check, and the
  generated `SessionCutoffTests` gained a test for it (copy it with the `sessionId` parameter of `UserToken`).
  Without the change nothing breaks — the app behaves as before.
- **A session an operator ends in AppManagement ends in the app within 30 seconds (commercial; Tools 2.10.0+,
  needs Asdamir.Data 2.5.0+ and an up-to-date control plane).** A user token is self-contained: the Gateway
  checks its signature and lifetime, and nothing in it says the session was ended. Until 2.10.0 a user an
  operator signed out kept working in the app until the access token ran out — 15 minutes by default. The
  Gateway now asks AppManagement in the background which sessions were ended (one request per interval for
  the whole app, signed with the app's service key) and refuses a token issued before its user's cutoff; the
  Server, on a refused call, asks for a renewal at once, finds it refused too, and sends the browser to sign
  in. `Sessions:CutoffPollSeconds` (Gateway, default 30) is the longest the user keeps working. While
  AppManagement cannot be reached the last answer stays in force and the failure is logged once — sessions
  then end as before, when the token runs out. Free mode has no control plane: its Gateway reads the
  ended sessions from the app's own database ([below](#asdamir-new-app-mode-free-what-the-app-keeps-itself-tools-2590)). **An existing app:** copy five pieces from a
  freshly generated app — in the Gateway's `Program.cs` the `AddCentralSessionCutoffs` block, its HTTP
  client and the `ISessionCutoffs` check in `OnTokenValidated`; in the Server the `GatewayRefusalHandler` on
  both Gateway clients and `AppUserSessionStore.MarkRefusedAsync`; and the generated `SessionCutoffTests`.
  `asdamir app doctor` names the registrations (`.AddCentralSessionCutoffs`, the handler) and the pin, but
  **not** the check inside `OnTokenValidated`: with the registration added and that line forgotten nothing
  is refused and nothing fails — the copied test is what catches it. The app needs a registered service key (`App:ServiceKeyPem`).
- **What counts as activity (Tools 2.5.2+).** Pointer, keyboard, wheel/trackpad and touch input, heard in the
  capture phase. Turning the wheel over a list now counts (it did not: the detector listened for `scroll` in
  the bubble phase, and `scroll` does not bubble). Script-driven scrolling deliberately does not count, or a
  page with a refreshing feed would never time out. Activity in one tab keeps the app's other tabs signed in
  and closes a warning one of them is showing (`BroadcastChannel`, which is per origin and therefore per app).

**What the generated Gateway enforces (BOTH modes).**

- **Tokens issued for another app are refused.** Signing key, issuer and audience are shared by every app
  under one control plane, so on their own they accept app A's user token at app B's Gateway. The Gateway now
  also requires a user token's `app_code` claim to equal its own `App:Code` (default: the app name; compared
  case-insensitively) and `token_use` to be `app`; a token without them fails authentication. Service tokens
  are unaffected — AppManagement's orchestration token is identified by its `client_id` claim and authorized
  by the `AppMgmtClient` policy.
- **The tenant comes from the signed token, and the middleware is actually in the pipeline.** `Program.cs`
  called `AddMultiTenancy()` without `app.UseMultiTenancy()`, so nothing resolved a tenant and every request
  ran as `default`. It now registers `ClaimsTenantResolver` (the tenant is the token's `tid` claim — never the
  `X-Tenant-Id` header, which any caller can set) and calls `app.UseMultiTenancy()` **after**
  `UseAuthentication()` (the resolver reads the authenticated user). The tokens issued today carry no `tid`,
  so a generated app is single-tenant and resolves to `default` — which is also the `TenantId` the entity
  sample seed uses. To run several tenants, have the issuer stamp `tid`; no Gateway change is needed.
- **The credential endpoints are rate-limited in both modes.** `gateway/auth/*` carries
  `[EnableRateLimiting("auth")]` in both, but the policy was registered only in free mode — in commercial mode
  the attribute named a policy that did not exist. The per-IP fixed window (`RateLimiting:Auth:PermitLimit` /
  `WindowSeconds`, default 10 / 60 s) is now registered and `UseRateLimiter()` is in the pipeline in both.

**The starter admin's e-mail may already be in use (Tools 2.9.1+).** An e-mail identifies one person across
the whole vault. When the address given to `new app` already belongs to a user there (another app's user, a
console operator), `register_<app>.sql` creates **no** user: it grants that person `Admin` on the new app, and
they sign in with the password they already have — the starter password `new app` printed does not apply. The
script prints which case it was: `Starter admin: created.`, `… already exists - left unchanged`, or
`… this e-mail already belongs to a user outside this app …`.

**`register_<app>.sql` refuses to run with the placeholder secret.** It ships with
`@ClientSecretEnc = N'<REPLACE_ME …>'` and MERGE-updates `dbo.Apps.EncryptedClientSecret` — so running it
as-is on an already-registered app used to overwrite a working secret with the placeholder text. It now
`THROW`s before touching `dbo.Apps` while the placeholder (or an empty value) is still there; `new app`'s
next steps list the step that replaces it (`asdamir secrets encrypt --value <raw> --key <AppManagement's
Security:EncryptionKey>`) **before** the step that runs the script. With `sqlcmd`, pass `-b` so the script
stops at the error.

**`register_<app>.sql` registers the app as centrally managed.** The generated app reads its localization and
settings from AsdamirVault on every request and keeps no local copy, so the script sets
`dbo.Apps.ReceivesSyncPush = 0` for it: AppManagement then writes a Localization / App Config edit centrally and
does **not** push it to the app's Gateway (which has no sync receiver) or queue a retry. The step is guarded —
against a vault older than `AsdamirVault_154` it prints `Sync push: NOT recorded …` and the rest of the script
runs; re-run the script after migrating that vault.

**Its settings carry their type (Tools 2.12.3+).** Each `@Cfg` row has a fourth column, the type code the
console edits and checks the value against (`1` number, `2` true/false; `0` text, `3` JSON). Earlier scripts
store the word `string` for every row; the console reads that as Text, and `AsdamirVault_200` gives the
framework's settings their real type. Re-running the script (and `seed_billing.sql`) adds the settings the
app lacks and leaves the ones it has alone (Tools 2.12.4+); an earlier script writes every value back to its
default, so an operator's change — or an entered Paddle key — is lost when it is run again.

**`run-tests.sh` is green only when the run was clean.** The generated wrapper used to discard `dotnet
test`'s exit code and print a skipped test as one quiet line. It now fails when `dotnet test` exits non-zero
with no failed test in the results (a compile, restore or testhost failure — the log tail is printed), fails
when a test project produced no results at all, lists every skipped test **with its reason** under a
`⚠️ N TEST(S) SKIPPED — NOT VERIFIED` block, probes for a Python that actually runs, and works from a path
containing spaces.

**`run-tests.sh` runs the four audits (Tools 2.36.1+).** Before the tests it runs `asdamir audit lint`,
`localization`, `permissions` and `seeds` from the app's root, and the run is red when one of them fails. With no
`asdamir` on the machine, or a version that does not know a gate (exit `64`), it prints **GATE SKIPPED** — not a
pass — and `ASDAMIR_REQUIRE_AUDIT=1` turns that into a failure. `ASDAMIR=<path>` picks the tool.

**Background-run infrastructure (BOTH modes, default-on, since 1.4.0).** Every generated app scaffolds the
API-tier [background-run primitive](fundamentals/background-runs.md) — the reusable way to run a heavy
operation off the request thread (**trigger → run in the background → poll status/progress**), so a long op
(e.g. a large reconciliation, a bulk import) never blocks a request. `new app` wires it into the Gateway by
default: `builder.Services.AddBackgroundRuns(builder.Configuration)` in `Program.cs`, a fail-closed
tenant-scoped **status endpoint** `GET /background-runs/{id}` (`[Authorize]`; another tenant's run id returns
404, never leaks), and the store migration `db/migrations/V*__background_runs.sql` into the app's **own**
business DB (applied by `asdamir db apply`). It registers **no job handlers** — the runner idles until you
add one. To use it, implement `Asdamir.Core.BackgroundRuns.IBackgroundJobHandler` (keyed by a `JobType`
string; it can wrap an existing engine without changing its signature), register it in `Program.cs` with
`builder.Services.AddBackgroundJob<MyJobHandler>()`, then enqueue from a controller via
`IBackgroundRunService.EnqueueAsync(...)` and poll the status endpoint. Single-node today (see the
[background-run fundamentals page](fundamentals/background-runs.md) for the HA caveat). Generated apps
therefore pin **Asdamir.Core `1.4.0` / Data `1.3.0`** (the primitive's home).

### `asdamir new app`: the app's own database on Oracle (`--db oracle`)

An app's **own** database can be Oracle Database (23ai and later) — a commercial app since Tools 2.43.0, a
free-mode app since Tools 2.45.0:

```bash
asdamir new app Shop --db oracle --connection-string "User Id=shop;Password=…;Data Source=//host:1521/SERVICE"
```

- **What is written for Oracle:** `db/migrations` (the demo table and its procedures, the demo rows, the
  background-run store) as PL/SQL; the Gateway references `Asdamir.Data.Oracle` and registers its connection
  factory (`AddOracleDataAccess`); its readiness check opens an Oracle connection.
- **The generated C# is the same.** A repository still calls `dbo.Orders_Insert` with `@`-less parameter
  names; the Oracle connection carries the call out (`Orders_Insert`, `p_Number`, a result set as a cursor).
  See [Data Access → Oracle](fundamentals/data-access.md).
- **`new entity` / `new feature`** read the product from the app (`.asdamir/template.json`, `"database"`) and
  write the entity's migration as PL/SQL: `NVARCHAR2`, `NUMBER(10)` / `NUMBER(19)` / `NUMBER(18, 4)`,
  `NUMBER(1)` for a bool, `TIMESTAMP(7)`, `RAW(16)` for a Guid. A table or column whose name Oracle reserves
  (`Order`, `Number`, `Size`, `Rows`, …) is written quoted. Apply with
  `asdamir db apply --provider oracle --migrations src/<App>.Gateway/db/migrations`.
- **The database is a schema that already exists** (a user): there is no `--create-database`, and `new app`
  asks for no SQL login. With `--connection-string` the migrations are applied; without it the files are
  written and the command to run is printed.
- **The vault follows:** `--vault-provider` defaults to `oracle` when `--db` is `oracle`. Say
  `--vault-provider sqlserver` for an Oracle app that registers with a SQL Server vault.
- **The two products are independent — an installation may mix them.** An app reaches the vault only through
  AppManagement's API, so its own database can be on one product and the vault on the other, in either
  direction, and different apps of one installation can differ:

  ```bash
  asdamir new app Shop   --db sqlserver --vault-provider oracle      # AppManagement on Oracle, this app on SQL Server
  asdamir new app Ledger --db oracle    --vault-provider sqlserver   # AppManagement on SQL Server, this app on Oracle
  ```

  Both directions run end to end in the browser tests (sign-in answered by the vault's product, the feature
  page's rows read from the app's). What is chosen at `new app` stays: one app does not span two products, and
  there is no command that moves an app's data from one product to the other. Since Tools 2.50.0 the
  registration script also tells AppManagement which product the app's own data is on (shown on its Apps
  screen); against an AppManagement that does not know the field yet the script skips that step with a note.
- **An empty text is NULL on Oracle:** a required text column refuses `''`, which SQL Server accepts.
- **`add field` and `rollback <Name>` work on an Oracle app (Tools 2.44.0).** `add field` writes and applies
  the Oracle form of its migration; `rollback <Name> --connection "<Oracle connection>"` drops the entity's
  table, its five procedures and its journal rows. Two differences from SQL Server, both said by the command:
  a **required text** column cannot be added (an empty text is NULL on Oracle, so existing rows would have no
  value — pass `Name:string?`), and the rollback's database steps are **not one transaction** (Oracle commits
  at every `DROP`); each is safe to repeat, so a run that stopped is finished by running it again.
  `-S`/`-d`/`-U`/`-P` are refused there (exit `64`).
- **A free-mode app can be on Oracle too (Tools 2.45.0):** `asdamir new app <Name> --mode free --db oracle`.
  The app's one schema then holds everything it has — users, roles, menus, texts, settings, single sign-on
  links, the audit trail and its business tables — as Oracle tables and PL/SQL procedures the unchanged
  Gateway code calls. The seed's rows (permissions, settings, about a thousand texts in three languages) are
  the rows of the SQL Server seed, written as PL/SQL when the app is generated: both databases are seeded
  from one list. `new page` / `new feature` write the page's menu, permission and texts in the Oracle form,
  and `rollback <Name> --connection …` removes them with the table. Apply with
  `asdamir db apply --provider oracle --migrations db/migrations` (there is no `--create-database`: the
  schema's user is created by a DBA).
- **`--billing` works with `--mode free --db oracle` (Tools 2.46.0):** the plans, billing accounts,
  subscriptions, invoices, payment methods and the webhook journal are Oracle tables in the app's own schema,
  with the eighteen procedures the local billing store calls, and the Payment page's permission, menu and
  texts. (Commercial `--billing` on Oracle already worked: that billing data is in the vault.)
- **`rollback app` leaves an Oracle app's schema where it is and says so** — on purpose: the schema is a user
  a DBA created, not something this tool made, and the tool does not drop it (`DROP USER <schema> CASCADE`,
  by a DBA, removes it).
- `app doctor` compares an Oracle app with a reference generated for Oracle.

### `asdamir new app`: an AsdamirVault on Oracle (`--vault-provider`)

A commercial app is registered by running `db/admin-onboarding/register_<app>.sql` against the AsdamirVault of
your AppManagement. That script is written for the database product the vault runs on (Tools 2.40.0):

```bash
asdamir new app Shop --vault-provider oracle     # sqlserver is the default
```

- **`sqlserver`** (default): the T-SQL script, as before.
- **`oracle`**: the same registration as one PL/SQL script — the app row, its permissions, the Admin role and
  its grants, the starter admin, the Dashboard menu, the app's settings and its texts in three languages. It
  writes the same rows as the SQL Server script. Apply it with the Oracle runner, the connection in the
  environment:

  ```bash
  export ASDAMIR_VAULT_CONNECTION="User Id=…;Password=…;Data Source=//host:1521/SERVICE"
  asdamir db apply --provider oracle --migrations db/admin-onboarding
  ```

  For `db/admin-onboarding` the tool never uses the app's own connection (see *Connection resolution* under
  `db apply`): that folder is for AsdamirVault, and the vault is named by this variable or by `--connection`.

  As on SQL Server it stops while the `<REPLACE_ME …>` client secret is still in it (here the variable is
  `v_secret`), changes nothing that is already there when it runs again, and prints what it did (which of the
  three starter-admin cases applied, whether the service key was registered).
- **Everything else the app runs against the vault follows (Tools 2.41.0).** The choice is recorded in the
  app (`.asdamir/template.json`, `"vaultProvider"`), and the billing seed (`--billing` → `seed_billing.sql`),
  the two seeds of `new page` / `new feature` (`seed_menu_<plural>.sql`, `localize_<plural>.sql`) are then
  written as PL/SQL too. They land in `db/admin-onboarding` beside the registration script, and the same
  `db apply --provider oracle --migrations db/admin-onboarding` applies whatever is new there — each script
  once. A seed applied before the app is registered stops with "is not registered" and changes nothing:
  register first. `new feature --vault-connection "<Oracle connection>"` applies its two seeds to the Oracle
  vault directly.
- An app generated by Tools 2.40.0 with the option has no record: add `"vaultProvider": "oracle"` to its
  `.asdamir/template.json`, or `new page` writes its seeds for SQL Server.
- **The commands that work on the vault do so on Oracle too (Tools 2.42.0):** `rollback <Name>
  --vault-connection` (the feature's menu, permission and grants), `rollback app <Name> --vault-connection`
  (the app's registration and every row scoped to it) and `localization verify` (seed files against the
  vault's texts). They read the vault's product from the app's record; **`--vault-provider sqlserver|oracle`**
  on each of the three overrides it, and is how you say it when there is no app folder to read
  (`rollback app` after the folder is gone, `localization verify --path` outside an app). For
  `localization verify` an Oracle vault is named by a full connection string (`--connection`, or
  `$ASDAMIR_VAULT_CONNECTION`); `--server` / `--database` / `--user` describe a SQL Server and are refused.
- The app's **own** database is chosen separately, with [`--db`](#asdamir-new-app-the-apps-own-database-on-oracle-db-oracle).
- Refused before anything is written (exit `64`): `--vault-provider oracle` with `--mode free` (a free-mode app
  has no vault — its own database is chosen with `--db`); any other value.

### `asdamir new app`: who manages the app's users and roles

The mode decides it:

- **A free app manages itself.** It has a **Users** page (`/users`, permission `users.manage`) and a **Roles** page
  (`/roles`, permission `roles.manage`) over its own database, for its own `Admin`. The rules they enforce are in
  [Authorization → Who manages an app's users and roles](fundamentals/authorization.md#who-manages-an-apps-users-and-roles).
- **A normal (commercial) app is managed only from AppManagement, by the super admin.** It has neither page, neither
  permission and no endpoint for them. Its starter role `Admin` holds every permission of the app's own work.
  *(Apps generated by Tools 2.55.0 to 2.57.0 have the two pages: see the upgrade note below.)*

| | `--mode commercial` | `--mode free` |
|---|---|---|
| Server | `Components/Pages/ResetPassword.razor` | `Users.razor`, `Roles.razor` |
| Gateway | nothing: users and roles are changed on the console's own pages | `Auth/AppAdministration.cs` — serves `gateway/users/*`, `gateway/roles/*` from the app's own tables |
| Seed | `db/admin-onboarding/seed_app_address.sql`, applied to **the vault** after `register_<app>.sql`: the app's `App:PublicUrl` setting | `db/migrations/V…__freemode_app_administration.sql`: the two permissions, their grant to `Admin`, the menu entries, the pages' texts, `Roles.IsActive` and the `AppAdmin_*` procedures |
| Texts | `db/admin-onboarding/seed_app_texts.sql` — texts only, in three languages: the reset page and the shell (theme / language / dark-mode controls, "access denied", "not found", "too many attempts") | the shell's: `db/migrations/V…__freemode_app_texts.sql` |
| Password reset | a mail that names the app and opens the app's `/reset-password` page, asked for by the user or sent by the super admin | a temporary password set by the administrator (no mail) |
| Generated tests | `tests/<App>.Gateway.Tests/CentralAccountsTests.cs` | `AppAdministrationTests.cs`, against an in-memory repository |

Commercial, a **new** app: `asdamir db apply --migrations db/admin-onboarding` runs all its scripts in order. If you
run them by hand, run `seed_app_address.sql` and `seed_app_texts.sql` after `register_<app>.sql` — without the first the
app's reset mail is not sent, without the second its pages show text keys. Both add only what is missing. In an app that
is registered already apply **one file at a time** with [`--file`](#db-apply-one-script-file). Set `App:PublicUrl` (App
Config, under the app) to the address users open the app at; it is seeded with the Server's development address.

On Oracle (`--db oracle` for a free-mode app, `--vault-provider oracle` for a commercial one) the same files
are written in their Oracle form.

**Who may enter, and what the administrator manages.** A person enters the app only with an active role in it.

- **Commercial:** the person's account belongs to the installation and may be used in several apps. The super admin
  adds people, gives them roles in each app and takes them out on the console's Users page. A super admin does not
  enter the app without a role in it. See
  [Authorization → One identity per person](fundamentals/authorization.md#one-identity-per-person-access-granted-per-app).
- **Free:** the app is the only one, so its administrator manages the accounts themselves. The migration
  `V…__freemode_access_by_role.sql` makes sign-in, the second step, token renewal and single sign-on ask for
  an active role; it prints the active accounts that hold none — they cannot sign in until they are given one.

**A normal app that still has the two pages (generated by Tools 2.55.0 to 2.57.0; upgrade note, Tools 2.58.0).** The
control plane first: from the release that carries `AsdamirVault_306` on it no longer answers these pages, so until the
app is upgraded they show an error; everything else in the app works, and the migration changes no registered app. Then,
in the app's folder:

1. Raise the `Asdamir.*` pins, generate a fresh app of the same name and mode in another folder, and run
   `asdamir app doctor`. It lists the pages and their controller under **FILES TO REMOVE**.
2. `asdamir app remove-administration` writes `db/admin-onboarding/remove_administration_<app>.sql` and prints the files to
   delete and the command that applies the script ([below](#app-remove-administration)). Nothing is deleted yet.
3. Delete the listed files: Server `Users.razor`, `Roles.razor` and their style sheets; Gateway
   `Controllers/AppAdministrationController.cs`; `tests/<App>.Gateway.Tests/AppAdministrationTests.cs`;
   `db/admin-onboarding/seed_app_administration.sql`.
4. Copy from the fresh app: `db/admin-onboarding/seed_app_address.sql`,
   `tests/<App>.Gateway.Tests/CentralAccountsTests.cs`, and `SmokeFactory.cs` (one of your own can stay as it is).
   `seed_app_address.sql` need not be applied: the app has its `App:PublicUrl`.
5. Apply the script to the vault, and look at what it prints:

   ```bash
   export ASDAMIR_VAULT_CONNECTION="<connection string of the vault, read from a secret store>"
   asdamir db apply --migrations db/admin-onboarding --file remove_administration_<app>.sql   # Oracle vault: --provider oracle
   ```

   It removes, for this app only, the menus `/users` and `/roles`, the grants of `users.manage` and `roles.manage` and
   the two permissions. No user and no role is touched, and `Admin` keeps everything else it holds.
6. `CLAUDE.md` is your file: replace the rule *users and roles are managed on `/users` and `/roles`* with the fresh
   app's.
7. Run the tests, then `./restart-<app>.sh`.

A role that held only those two permissions gives nothing afterwards; whoever has no other role still signs in and sees
an empty menu. Who managed the app's people in the app until now asks the super admin — or is given a console role with
the Users page.

**An app generated by Tools 2.54.0 or older (upgrade note).** Raise the `Asdamir.*` pins to the ones this tool writes,
generate a fresh app of the same name and mode in another folder, and run `asdamir app doctor` in yours. "Copy" and
"replace" below mean: from the fresh app. Do the [second sign-in step](#asdamir-new-app-the-second-sign-in-step)'s note
in the same go; the two share files.

1. **Copy the files doctor lists as missing.** Server, `Components/Pages/`: `NotFound.razor`; free also `Users.razor`
   and `Roles.razor`; commercial also `ResetPassword.razor`. Each with its `.razor.css` where it has one — **doctor does
   not list `ResetPassword.razor.css`.** Gateway, free: `Auth/AppAdministration.cs`.
2. **Replace the files doctor lists as different:** the Gateway's `Audit/` files (commercial: a relayed change is
   recorded once, by the control plane).
3. **`Program.cs`, by hand.** Both tiers: `builder.Services.AddPermissionPolicies();` with
   `using Asdamir.Core.Authorization;` — without it a page or controller that asks for `perm:<code>` fails with "policy
   not found". Gateway: `builder.Services.AddProblemDetailsTexts();` directly after `AddControllers(…)` if the app is
   older than 2.54.0 — without it a refusal is shown as "Not Found" in English; commercial, the `IsSessionEnded(` check
   in `OnTokenValidated`; free, the `IsEnded(` check there and `AddSingleton<…AppAdminSessions>()`. Server: the block
   `UseStatusCodePagesWithReExecute(…)` + `UseCompleteStatusPages()` and the line `DisplayTime.Configure(…)`, after `builder.Build()`
   ([below](#asdamir-new-app-times-and-the-not-found-page)).
4. **Commercial, the Gateway's `AuthController`:** point `forgot-password` at `app-forgot-password` and add the
   `reset-password` action with its request record. (Replacing the file, as the second step's note says, does both.)
5. **The pages that were English or silent.** Replace each, or carry the named part over if you changed the file;
   doctor lists all but the last:

   | File (`src/<App>.Server/Components/…`) | What is new |
   |---|---|
   | `Layout/DarkModeToggle.razor`, `Layout/LanguageSelector.razor`, `Layout/ThemeSelector.razor` | the label is `L["App.Shell.DarkMode"]`, `…Language`, `…Theme` |
   | `Layout/MainLayout.razor` | the error bar reads `App.Shell.Error` / `Reload`; the profile menu's *Account security* link |
   | `Layout/NavMenu.razor` | the `payment` icon (the `"payment" => …` line) — without it a menu with that icon shows three dots |
   | `Pages/AccessDenied.razor` | the page's texts (`App.Denied.*`, `App.Shell.BackHome`) |
   | `Pages/ChangePassword.razor` | `OnSubmit=` in place of `OnValidSubmit=`: an empty or mismatched password says so |
   | `Pages/Login.razor` | a refused sign-in after too many attempts reads `App.Login.TooMany`, not "wrong password" |
   | `Pages/Home.razor` — **doctor does not list it** (an app writes its own) | the title: `<PageTitle>@L["App.Nav.Dashboard"] — …</PageTitle>` |

   Copy the style sheets `Pages/ChangePassword.razor.css` and (commercial) `Pages/ForgotPassword.razor.css` too (doctor
   does not compare them): the fields' borders were too faint to see. **Free mode:** replace `Pages/AuditTrail.razor`
   (it asks for `perm:audit.view` itself), and delete `Pages/ForgotPassword.razor` and its style sheet — a free-mode app
   sends no reset mail, and the page said it had.
6. **The texts.** Commercial: copy `db/admin-onboarding/seed_app_texts.sql` and apply that one file to the vault:

   ```bash
   export ASDAMIR_VAULT_CONNECTION="<connection string of the vault, read from a secret store>"
   asdamir db apply --migrations db/admin-onboarding --file seed_app_texts.sql        # Oracle vault: --provider oracle
   ```

   Free: copy the migration `V…__freemode_app_texts.sql` doctor lists. Both add only missing texts; one you translated
   stays. `asdamir audit localization --path src --path db` is clean when nothing is missing.
7. **The app's address, or the permissions and menus.** Commercial: copy `db/admin-onboarding/seed_app_address.sql` and
   apply it the same way (`--file seed_app_address.sql`), then set `App:PublicUrl` on the console. **Doctor does not
   compare that folder, so steps 6 and 7 are on you**: without them pages show keys and no reset mail is sent. **Do not run the whole folder
   and do not copy the fresh `register_<app>.sql`**: the vault may not have your registration script in its journal, and
   then it runs again with its placeholder secret and the starter administrator. Free: copy
   `V…__freemode_app_administration.sql` and `V…__freemode_access_by_role.sql`, then `asdamir db apply`.
8. **Tests.** Copy `tests/<App>.Gateway.Tests/CentralAccountsTests.cs` (free: `AppAdministrationTests.cs`) and replace `SmokeFactory.cs`. If your app has
   its own `SmokeFactory`, keep it and add what the generated tests use:
   - commercial — `ControlPlaneCalls` with `All` (method + path of each call to AppManagement) and
     `Authorizations` (path + the `Authorization` header it carried), `AuditEntries`, `SessionCutoffs`, all three
     registered as singletons the stand-in writes to; and in the stand-in's answers: a path containing
     `/app-security`, or ending in `/app-forgot-password` or `/app-reset-password`, answers `{}`; `/app-localization`
     answers the list of texts your tests expect;
   - free — nothing: that `SmokeFactory` did not change.
9. **The project rules.** `CLAUDE.md` is your file and doctor does not compare it. The fresh one has six new
   rules; copy those you want people and assistants to keep: *a menu entry that is not shown is not a
   refusal*, *who manages users and roles*, *the second sign-in step is a setting*, *an account
   is not access*, *a form says why it refused*, *a time is shown with `ToDisplayTime()`*.
10. `./restart-<app>.sh` (texts and menus are read at start), sign in as the administrator; free: Users and Roles are in
    the menu.

**Sign-in fixes for a free-mode app (Tools 2.57.0).** Run `asdamir app doctor`; replace `Auth/AppAdministration.cs`
if it lists it as different, and carry the three lines it lists for `Controllers/AuthController.cs` over from a fresh
app (or replace the file, if you never changed it): `Refresh` takes `[FromServices] AppAdminSessions sessions` and refuses a session that was ended after it began;
`ChangePassword` takes it too, counts a wrong current password like a wrong sign-in, refuses while the account is
locked, and ends every session (`sessions.End(userId, signsInAgain: true)`) before it revokes the refresh tokens. In
`Login`, the branch for a locked account pays for a password check as the branch for an unknown one does. The second
step's part of the same release is the next note; do both, then copy the test file `SecondStepTests.cs`.

**The second step is proved before another is added (Tools 2.57.0; both modes).** Run `asdamir app doctor` and
take the files below from a freshly generated app of the same name and mode.

*Commercial* — after the control plane is on the release that carries `AsdamirVault_294`:

1. Replace the files doctor lists as different: the Gateway's `SecurityController.cs`, the Server's
   `Auth/AuthEndpoints.cs` and `MySecurity.razor`.
2. Replace `Controllers/AuthController.cs` and `Login.razor`, or carry over the parts doctor names: `ChangePassword`
   sends the caller's `Authorization` header on to the control plane; the sign-in page shows the set-up when the answer to
   a code is `secondStep.enrolmentRequired`.
3. The texts need no script: `AsdamirVault_294` gives them to every app. Copy `db/admin-onboarding/seed_second_step.sql`
   over the old one so that `asdamir audit localization` finds the new keys, and do **not** apply it again:
   it would put the seeded words back over texts you edited. Then
   `./restart-<app>.sh`.

Until then the app keeps working, with two readable refusals: someone **with** a second step cannot change the password in
the app (their old page sends no evidence of the session; *Forgot password* works), and someone who receives codes by
SMS cannot set an authenticator up in an app that accepts only an authenticator.

*Free mode:*

1. Copy `db/migrations/V…__freemode_second_step_proof.sql`, keeping its name — it must sort after the app's
   `V…__freemode_second_step.sql` and `V…__freemode_app_administration.sql` — and run `asdamir db apply` **before** the
   new Gateway starts: the new code calls procedures this file creates.
2. Replace the files doctor lists as different: `Auth/SecondStep.cs`, `Auth/AppAdministration.cs`,
   `Controllers/SecurityController.cs`, the Server's `Auth/AuthEndpoints.cs` and `MySecurity.razor`.
3. Replace `Controllers/AuthController.cs`, `Auth/FreeIdentityRepository.cs` and `Login.razor`, or carry over the lines
   doctor names. In the repository that is the optional `AppAdminSessions` constructor argument and the line that ends
   the person's sessions when a spent refresh token comes back.
4. Copy the test file `SecondStepTests.cs`, run the tests, `./restart-<app>.sh`.

**From an app that already has these pages (generated by Tools 2.55.0) to access by membership.** Run
`asdamir app doctor` and replace the files it lists as different (free: `Users.razor`, `Auth/AppAdministration.cs`; a
commercial app's two pages go away instead, see the first upgrade note of this section). Then:

- **Commercial:** the control plane first (it must carry `AsdamirVault_291`). An app generated before this release keeps
  its old sentence for a person single sign-on does not let in; change `App.Login.Sso.NotLinked` on the console's
  Localization screen if you want the new one.
- **Free:** copy the migration doctor lists (`V…__freemode_access_by_role.sql`), `Auth/FreeIdentityRepository.cs`
  and `Controllers/AuthController.cs` (or, if you changed that file, the four lines doctor lists), and the
  tests `AppAdministrationTests.cs`, `PasswordPolicyTests.cs` and `TwoFactorSignInTests.cs`. Apply the migration
  **before** the new Gateway starts, and read what it prints: an active user with no active role can no longer
  sign in until one is given on the Users page.

**Separation of duties and "nobody gives more than they hold" (Tools 2.57.0).** Two rules about
who may be given what; what they mean is in
[Authorization → Separation of duties](fundamentals/authorization.md#separation-of-duties) and
[Nobody gives more than they hold](fundamentals/authorization.md#nobody-gives-more-than-they-hold).

**What changes for people, before you upgrade:** a user who has `users.manage` but is not an `Admin` can no longer
give `Admin` or any role that gives more than they hold themselves, nor change the password, second step, name or access of somebody who
holds more; the same goes for `roles.manage` and a role's permissions, and for a console operator who is not a super
admin (they need a role **in the app** that holds what they give). If your helpdesk works that way, give its role the
permissions it hands out, or leave those changes to an `Admin`. The separation rules change nothing until the app declares
one, and they never apply to the role `Admin` or to whoever holds it.

- **Commercial:** the control plane first (`AsdamirVault_303`, `_304`, `_305`): from then on both rules hold for the app,
  whatever version it is. The console's Roles page shows an app's rules and what breaks them (Tools 2.58.0's control plane).
- **Free:** raise the `Asdamir.*` pins in `Directory.Packages.props` to a fresh app's first (the new files need the newer
  `Asdamir.Core`); then replace the same page files, `Auth/AppAdministration.cs`, `Auth/SecondStep.cs` and `AppAdministrationTests.cs`, and copy the two
  migrations doctor lists (`V…__freemode_separation_of_duties.sql`, `V…__freemode_authority.sql`). Apply them
  **before** the new Gateway starts: it asks both on every change.
- **To declare a rule:** a script of your own with `SeparationRule_Declare`, after the scripts that grant the permissions.
  Read what it prints; put existing violations right on the Roles page (a normal app: the console's) or in the same script, by name. A later run of an old
  seed that grants both sides to one role other than `Admin` is refused — correct that seed.

### `asdamir new app`: the second sign-in step

Every generated app — both modes, no option — can ask for a second step after the password: an authenticator app
(QR set-up), recovery codes, and a sent code. What it is, the settings and the administrators' floor are in
[Authentication → Two-factor authentication](fundamentals/authentication.md#two-factor-authentication-2fa).

| | `--mode commercial` | `--mode free` |
|---|---|---|
| Server | `Components/Pages/MySecurity.razor` (`/my-security`, in the profile menu); the second step, the set-up and the recovery codes on `Login.razor`; a lost step is reset on the console's Users page | the same pages; the reset action is on the app's own `Users.razor` |
| Gateway | `Controllers/SecurityController.cs` and `AuthController` relay to the control plane | `Auth/SecondStep.cs` decides, `Controllers/SecurityController.cs` serves |
| Where it is kept | the vault, once per person: one set-up serves every app they use | the app's own database (`UserSecondSteps`, `UserRecoveryCodes`) |
| Settings | `TwoFactor:Required` = `none`, `TwoFactor:Methods` = `totp,recovery,sms,email` — App Config, under the app | `TwoFactor:Required` = `none`, `TwoFactor:Methods` = `totp,recovery,sms`, `TwoFactor:AdminFloor` = `remind`, `TwoFactor:Issuer` = `Asdamir` (set it to your app's name: it is what an authenticator app shows) — the app's own `AppConfigurations` rows, read with its other settings |
| Seed | `db/admin-onboarding/seed_second_step.sql`, applied to **the vault** after `register_<app>.sql` | `db/migrations/V…__freemode_second_step.sql` |
| Generated tests | in `CentralAccountsTests.cs` | `SecondStepTests.cs` |

As shipped nobody's sign-in changes: a person is asked only after setting an authenticator up. An administrator who has
not is taken to *Account security* after signing in, and may go on without. Set `TwoFactor:Required` to `admins` or `all` to
make the step a condition: whoever has none sets it up on the sign-in page.

In free mode the starter administrator is the only one who can reset a lost second step. Keep the recovery codes, or
make a second administrator: with neither, the way back is the database (delete the user's `UserSecondSteps` and
`UserRecoveryCodes` rows).

**An existing app (upgrade note).** Raise the `Asdamir.*` pins to the ones this tool writes first — the free-mode
Gateway does not compile on an older `Asdamir.Core` — and run `asdamir app doctor`. Then, from a freshly generated app
of the same name and mode:

1. Copy the files doctor lists as missing — Gateway: `Controllers/SecurityController.cs` (free also
   `Auth/SecondStep.cs`); Server: `Components/Pages/MySecurity.razor`, `MySecurity.razor.css`.
2. Replace the files it lists as different — free: `Users.razor` and the Gateway's `Auth/AppAdministration.cs`.
3. Replace `Controllers/AuthController.cs`, `Components/Pages/Login.razor` **and `Login.razor.css`** (free also
   `Auth/FreeIdentityRepository.cs`). If you changed one of them, carry over the parts doctor names instead:
   `method = req.Method` and the actions `SendSecondStepCode`, `StartEnrolment`, `ConfirmEnrolment` in the controller;
   in the page everything from the code form on. **Doctor does not list the style sheet or the repository.**
4. In `Components/Layout/MainLayout.razor` add the profile-menu link with the class `user-item my-security`, copied
   from the fresh app.
5. The texts and settings. **Commercial:** copy `db/admin-onboarding/seed_second_step.sql` and apply that file to the
   vault (`asdamir db apply --migrations db/admin-onboarding --file seed_second_step.sql`) — doctor does not compare
   that folder, and without it the new pages show English fallbacks or keys. **Free:** copy
   `db/migrations/V…__freemode_second_step.sql`, keeping its name, and run `asdamir db apply`. A setting the app already
   has stays; the texts of the second step (`SecondStep.*`, `Security.*`) take the seeded words.
6. Tests: copy `CentralAccountsTests.cs` (free: replace `AppAdministrationTests.cs`) and replace `SmokeFactory.cs` (one of
   your own: add the members named [above](#asdamir-new-app-who-manages-the-apps-users-and-roles), step 8); free also adds `SecondStepTests.cs` and
   replaces `TwoFactorSignInTests.cs` and `PasswordPolicyTests.cs`.
7. `./restart-<app>.sh`; open *Account security* from the profile menu.

**The code page says where the code is (upgrade note, Tools 2.57.0).** The page used to put "Use a
recovery code" between the code box and the button, so it read as the thing to do. It now names the authenticator
application on the phone, labels the box "6-digit code on your phone", and keeps the other ways under the button after
the question "Can't reach your phone?". An existing app, from a freshly generated one of the same name and mode:

1. Replace `Components/Pages/Login.razor` and `Login.razor.css` (`asdamir app doctor` lists neither). If you changed
   the page, carry over two things: the code box's label (`SecondStep.CodeTotp` when the method is `totp`) and the
   `<div class="login-methods" data-testid="second-step-others">` block after the button.
2. The texts. **Commercial:** nothing to do — `AsdamirVault_300` gives them to every app and replaces the two changed
   sentences where nobody had edited them. **Free:** the journal does not run `V…__freemode_second_step.sql` again, so
   copy the five keys `SecondStep.CodeTotp`, `SecondStep.Others`, `SecondStep.Others.totp`, `SecondStep.Prompt.totp`
   and `SecondStep.Use.recovery` from the fresh app's file into a migration of your own (15 rows, the same procedure
   call) and run `asdamir db apply`.
3. `./restart-<app>.sh`: the texts are read at start.

The control plane must be on the release that carries `AsdamirVault_286` for a commercial app. In the other order —
control plane first, app later — people keep signing in: the old page asks for "the code" and an authenticator's code is
accepted there. It cannot show the set-up, so leave `TwoFactor:Required` at `none` for that app until its Server is
upgraded.

**The app has a phone app?** It needs its own upgrade before a second step is required of its users:
[Mobile App → Upgrading an existing mobile app](mobile.md#upgrading-an-existing-mobile-app).

### `asdamir new app --mode free`: what the app keeps itself (Tools 2.59.0)

A free-mode app has no control plane, so what a commercial app is told by AppManagement it keeps in its own database.

**Ended sessions outlive a restart.** Making a user passive, setting or changing a password, *End sessions* and a refresh
token that is used twice end every session of that user. The refresh token was refused by the database already; the
**access token** was refused from the Gateway's memory only, so after a restart one that had been ended worked again until
it expired. The Gateway now reads the moment from `Users.SessionsEndedAtUtc` before it judges the first token and every
half minute after that. That is also how a second Gateway of the same app learns of it: within half a minute, where before
it never did. While the database does not answer, what is already known goes on counting and one warning is logged. There
is one moment per user, so nothing grows; one older than any living access token is not read.

**A password an administrator chose is changed by its owner.** Somebody created on the Users page, or given a password
there, is asked for a password of their own at the next sign-in (after the second step, if they have one): until then
the session opens the *Change password* page and nothing else. Its access token carries only the marker
`password_change_required`, the Gateway answers everything but the change itself with 403 `auth.password_change_required`,
and there is no refresh token. The password the administrator chose is not accepted as the new one. Not asked: whoever set
their own password (on the Users page, by *Change password* or by a reset link), the starter administrator, and whoever
signs in with single sign-on. A password set before the upgrade stays as it is.

**The last administrator, counted under a lock.** The rules "you cannot take your own administration" and "the app is
never left without an administrator" were read first and written after, so two changes at the same moment could each be
right and together leave nobody. Every change that can take administration away now counts under the lock all role
changes share, before and after, and is undone when the count says no. The refusals are the ones the pages already had.

**An authenticator key that cannot be read.** When `Security:EncryptionKey` was replaced without
`asdamir secrets rotate-key`, a code of the authenticator app was answered with an error 500. It now says that the
stored key cannot be read and what helps (`auth.second_step_unreadable`), spends no attempt, and the log names the user.
A recovery code still signs in as long as the encryption key is the one it was made with.

**The error log.** A commercial app's warnings and errors reach AppManagement's Error Monitoring; a free-mode app's went to
the console and the log files only. The app now keeps them in its own table, `AppLog`, and shows them on `/errors`:

| | |
|---|---|
| What is recorded | every line of level Warning or higher: the Gateway's own, and the Server's (pages). Values named like a secret (`Password`, `Token`, `ApiKey`, …) are redacted before, as in the log files; an exception's own text is recorded as it is, also as in the files |
| The page | `/errors`, newest first, read page by page from the database: severity, first and last day, only unresolved (the default), search in message, source and error key; details with the trace; *Mark as resolved*, which also marks the open entries with the same error key |
| Permissions | `errors.view` (the page and its menu entry) and `errors.manage` (marking), both granted to `Admin` only |
| How long | the setting `ErrorLog:RetentionDays` (30; 1 to 3650, on the Settings page). The Gateway deletes older entries, a minute after it starts and every hour |

- **Logging never waits for the database and never stops the app.** Entries go through a queue of a thousand; when it is
  full the oldest are dropped. While the database is down the entries are in the log file only, one line on the
  console says so, and what the failing write itself logs is not recorded.
- **The Server opens no database.** It sends its entries to the Gateway (`POST gateway/errors/ingest`) with a two-minute token
  signed with **`ErrorLog:ServerKey`**, a secret both tiers hold: an error on the sign-in page has no signed-in user, and an
  open endpoint would let anybody fill the table. `new app` sets the secret in both projects' user-secrets. In production set
  the same value (32 characters or more) in both tiers. Without it the endpoint refuses everybody, the Server says so once on
  its console, and its errors stay in its log file; the Gateway's own are recorded either way.
- It is this app's log for its administrator, not a monitoring product: nobody is notified.

**An existing free-mode app (upgrade note, from Tools 2.58.0).** `asdamir app doctor` lists every file and line named here
except the tests and the icon. Generate a fresh app of the same name, mode and database (`--mode free`, and `--db oracle` if yours
is on Oracle) in another folder and copy from it:
1. The migrations `db/migrations/V…__freemode_ended_sessions.sql`, `V…__freemode_password_and_administrators.sql` and
   `V…__freemode_error_log.sql`.
2. New files: Gateway `Auth/PasswordChange.cs`, `Logging/ErrorLog.cs`; Server `Services/ErrorLogSender.cs`,
   `Components/Pages/Errors.razor`; the tests `tests/<App>.Gateway.Tests/ErrorLogTests.cs`, `SecondStepTests.cs`,
   `AppAdministrationTests.cs`, `SmokeFactory.cs` and `AuthorizationMatrixTests.cs`, `tests/<App>.Server.Tests/ErrorLogSenderTests.cs`.
3. Replace the files doctor lists as different (Gateway `Auth/AppAdministration.cs`, `Auth/SecondStep.cs`,
   `Auth/AppSelfManagement.cs`; Server `Auth/AuthEndpoints.cs`, `Components/Pages/Users.razor`).
4. Files you may have changed, which doctor compares by the lines that matter: take over from the fresh app, or replace if
   untouched, Gateway `Auth/FreeIdentityRepository.cs` (`PasswordChangeDueAsync`) and `Controllers/AuthController.cs` (`OpenAsync`, the
   check in `ChangePassword`); Server `Components/Pages/Login.razor` (`RefusalAsync`) and `ChangePassword.razor`.
5. Gateway `Program.cs`: in `UseSerilog` the line `lc.WriteTo.Sink(services.GetRequiredService<….Logging.ErrorLog>());`, after it
   `….Logging.ErrorLogRegistration.AddErrorLog(builder.Services);`, and after `app.UseMultiTenancy();` the line
   `….Auth.PasswordChange.UseRequiredPasswordChange(app);`.
6. Server `Program.cs`: `UseSerilog((ctx, services, lc) => …` with
   `.WriteTo.Sink(services.GetRequiredService<….Services.ErrorLogSender>())` after the enrichers, and
   `….Services.ErrorLogSenderRegistration.AddErrorLogSender(builder.Services, gatewayUrl);` after the other HTTP clients.
7. `Components/Layout/NavMenu.razor`: the `"warning"` line of `Icon(…)`; without it the menu entry shows the general icon.
8. The secret, the same value in both projects:
   `KEY="$(openssl rand -base64 48)"`, then `dotnet user-secrets set "ErrorLog:ServerKey" "$KEY" --project src/<App>.Gateway`
   and the same with `src/<App>.Server`.
9. `asdamir db apply` **before** the new Gateway starts, then `./restart-<app>.sh`. The administrators sign out and in again:
   a permission is in the token they were given at sign-in.

### `asdamir new app --mode free`: the app's own Menus, Settings and Texts pages (Tools 2.58.0)

A free-mode app has no console beside it: **its `Admin` role is its super admin**, and what that role needs is in the
app, on the app's own database (SQL Server or Oracle). Beside Users, Roles and the Audit Trail there are three pages,
each behind its own permission, granted to `Admin` only:

| Page | Permission | What it does |
|---|---|---|
| `/menus` | `menus.manage` | every menu, passive ones and submenus included: add, edit (name, icon, address, order, parent, permission), make passive / active, delete. The navigation of whoever saves changes at once; everybody else sees it when they next open the app |
| `/settings` | `settings.manage` | the rows of `AppConfigurations`: change a value, make a setting passive (the app's default applies) and active again. Each says what it is for and **when a change applies** |
| `/texts` | `texts.manage` | every text of the screens in Turkish, English and Russian: search, "only missing translations", edit, add, delete one that was added here |

The page and its Gateway endpoints (`gateway/menus`, `gateway/settings`, `gateway/texts`) ask for the same permission. Every
change is in the audit trail with the old and the new value; for a secret it says only that it was replaced.

**Menus.**
- A passive menu hides what is under it; those menus stay active and come back with it. The list says *Parent is passive*.
- A menu that has menus under it is **not deleted** (they would come back on their own): delete or move them first.
- **The entry of the Menus page itself is always there**: it cannot be passive, deleted, put under another menu, or get
  another address or permission. So no administrator can lock everybody out of the page.
- The address is a page of this app (`/orders`) or empty for a menu that only groups others; two menus cannot have one
  address, and a menu cannot be put under itself or under a menu below it.
- **The permission of a menu decides who sees the entry, not who may open the page** — the page asks for its own
  permission. Making a menu passive or deleting it therefore takes nobody's access away, and gives nobody any.
- The name shown is the text `Menu.<Address>` when there is one (the dialog names the key); the name typed here is
  shown for a menu without it.

**Settings.**
- There is no "new setting": a row nothing reads would answer "saved" and do nothing. The rows are the ones the app is
  generated with, and the ones your own scripts seed.
- A value is checked against what its reader accepts (a range, a list, an https address), also when a passive setting is made active.
  For a row of your own code the check is the row's type (`ValueType`), and the page says that when it applies is up to the app's code.
- A **secret** is typed, never shown and never returned; it is stored encrypted with `Security:EncryptionKey`.
- The keys the framework protects (`Jwt:Key`, `Security:EncryptionKey`, `ConnectionStrings:*`, …) are neither listed nor accepted.
- `Authentication:*` and `TwoFactor:*` can be changed only by somebody who holds **every** permission of the app: whoever
  points sign-in at an identity provider of their own can sign in as anybody.
- A change applies at once in the Gateway that saved it, and within five minutes in others of the same app. The two
  token lifetimes (`Jwt:AccessTokenLifetimeMinutes`, `Jwt:RefreshTokenLifetimeDays`) apply after a restart, and say so.

**Texts.**
- All three languages are required, and a place that is filled in (`{0}`) must stay in each of them.
- A saved text is shown at once by the Server that saved it (`ApiStringLocalizer.RefreshAsync`, Web 2.24.0); if the app
  runs on several Servers, the others show it after a restart. The page says so.
- A text the app came with can be changed, not deleted. A script that is applied again does not undo a changed text.

**An existing free-mode app (upgrade note, from Tools 2.57.0).** Do the notes of
the releases in between first; the app needs Asdamir.Web 2.24.0. `asdamir app doctor` lists every file named here except the test.
1. Generate a fresh app of the same name, mode and database (`--mode free`, and `--db oracle` if yours is on Oracle) in another folder, and copy from it:
   Gateway `Auth/AppSelfManagement.cs`; Server `Components/Pages/Menus.razor`, `Settings.razor`, `Settings.razor.css`,
   `Texts.razor`; `db/migrations/V…__freemode_self_management.sql`; the test `tests/<App>.Gateway.Tests/AppSelfManagementTests.cs`.
   No line of `Program.cs` changes.
2. Replace `Components/Pages/Users.razor` and `Roles.razor`, which doctor lists as different (the icons).
3. An app that already has a page of its own at `/menus`, `/settings` or `/texts` keeps one of the two: two pages with
   one address stop the Server. The script adds no second menu for an address that has one.
4. `asdamir db apply` (it adds what is missing and changes no menu, setting or text of the app), then `./restart-<app>.sh`.
5. The administrators **sign out and in again**: a permission is in the token they were given at sign-in.

Measured on an untouched 2.57.0 app (`packaging/measure-upgrade.sh --mode free`): its tests, the four audits and doctor are
clean after these steps.

### `asdamir new app`: a password an administrator set (Tools 2.59.0)

A commercial app's sign-in page sends a person whose password was typed by an administrator to `/reset-password?first=1` to
set their own before anything opens
([what asks and what does not](fundamentals/authentication.md#a-password-somebody-else-set)). It also shows the control
plane's sentence when an authenticator key cannot be read. An existing app keeps signing such a person in directly. To bring it
up to date (`asdamir app doctor` lists the lines):

1. `Controllers/AuthController.cs` (Gateway): `PasswordChange` on `LoginRequest` and `TwoFactorVerifyRequest`, passed on as
   `passwordChange` in both calls.
2. `Login.razor` (Server): replace it, or carry over `passwordChange = true` in the calls, `PasswordChangeToken` on
   `LoginResponse`, `SetOwnPassword(…)` before a session is opened, and `RefusalAsync` / `SpeakingGateway`.
3. `ResetPassword.razor` (Server): replace it.
4. `db/admin-onboarding/seed_app_texts.sql`: take it from a freshly generated app, or add the three `App.Reset.FirstSignIn` rows.
   Without them the app's own `audit localization` is red. It need not be applied again: the control plane gives every app
   this text (`AsdamirVault_308`).

A phone app is unchanged: it signs the person in as before. Measured on an untouched 2.58.0 app: its tests, the four audits and
doctor are clean after these steps.

### `asdamir new app`: what a hostile caller can send (Tools 2.57.0)

A generated app refuses or neutralises input a caller chose: a form planted in a page posts to the app only
(`form-action 'self'`), a return address outside the site goes home, a logged value cannot start a log line of its own,
an audit entry with an over-long value is cut instead of lost (on Oracle the database refused the row, so a sign-in
attempt with a very long `User-Agent` left no trace), and a billing webhook body over 1 MB is refused unread. An
exception's text cannot start a log line that reads like an entry; a free app's single sign-on follows no redirect with
the code and the secret; and a host that answers under every name (`AllowedHosts: *`) says so at start outside
Development.

**An existing app (upgrade note).** Raise the `Asdamir.*` pins, run `asdamir app doctor`, then:

1. Replace the files it lists as different: `Auth/ThemeEndpoints.cs` in the Server; in a free app also the Gateway's
   file `Audit/Audit.cs`.
2. In the Server's **and** the Gateway's `Program.cs`: add `using Asdamir.Core.ErrorHandling.Logging;` when it is
   missing, change `.WriteTo.Console(…)` to `.WriteTo.SeparateEntries(to => to.Console(…))` and `.WriteTo.File(…)`
   likewise, and add `app.WarnWhenEveryHostIsAllowed();` after `app.UseTrustedProxies();`. Then set `AllowedHosts` to
   the names you serve ([Before you go live](web-security.md#before-you-go-live)).
3. In the Server's `Program.cs`: end the policy with `base-uri 'self'; form-action 'self'`, and add
   `.Enrich.With(new Asdamir.Core.ErrorHandling.Logging.SecretRedactionEnricher())` after the
   `.Enrich.WithProperty("App", …)` line.
4. **Free mode:** in the Gateway's `Program.cs`, the `AddHttpClient("sso")` registration ends with
   `.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })`. A provider
   configured at an address that redirects must be configured at the final one.
5. **Free mode with billing:** in `Controllers/BillingWebhookController.cs` take over `MaxBodyBytes`, `ReadBodyAsync` and
   the two lines that use them from a freshly generated app, and replace the test `ApiSecurityHeadersTests.cs`.

The app needs no migration and no new text. **AppManagement:** apply `AsdamirVault_297` (texts), then restart. An
operator still on the password of the installation guide sets their own at the next sign-in. Correct any
`App:PublicUrl` that is not a plain `https` address, or that app mails no links. **Mail:** a message to a malformed address
fails at once, with the reason on the Outbox page, instead of being tried again.

### `asdamir new app`: times and the not-found page

- **Times are shown in one zone, which you choose** — `Display:TimeZoneId` in the Server's `appsettings.json` (an IANA id;
  generated as `Europe/Istanbul` — set your own), not the zone of the machine the Server runs on. A container runs in UTC, so
  `ToLocalTime()` showed a time three hours off there. In a page of your own write `row.CreatedUtc.ToDisplayTime()`
  (`@using Asdamir.Web.Localization`); the package's own components use the same zone. Without the setting the
  zone is UTC, and with an id the machine does not know it is UTC with a warning in the log at start. Stored values stay
  UTC. A page that shows times says which zone they are in: `<AsdamirTimeZoneNote />`, or
  `<AsdamirPageBar ShowTimeZone="true" …>`; a grid column over a time sets `IsInstant = true` and is converted on screen, in
  the search and in the exported file, whose header names the zone
  ([UI components](ui-components.md#a-column-of-times-asdamirgridcolumnisinstant)).
- **An address that is no page** answers the app's own page with status 404 and the user's whole menu. The two lines
  belong together in `Program.cs`, in this order:

  ```csharp
  app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
  app.UseCompleteStatusPages();
  ```

  Without the second ASP.NET Core sends the page before its components have loaded their data, and the menu holds the
  Dashboard entry alone. Without `createScopeForStatusCodePages` a page that calls `NavigationManager.NotFound()` itself
  ends in an error.

**An existing app (upgrade note, from Tools 2.56.0 or older).** Needs the `Asdamir.Web` this tool pins. `asdamir app
doctor` lists the `Program.cs` lines above; copy them from a fresh app, with the `Display` section of
`src/<App>.Server/appsettings.json` (without it the zone is UTC). Replace `Components/Pages/MySecurity.razor`,
which doctor lists as different; free also the time column of `AuditTrail.razor`, which it lists as a required text. Doctor does not compare these three: copy
`ChangePassword.razor.css`, `ForgotPassword.razor.css` and `ResetPassword.razor.css` (visible field borders, space between
the fields and the button). A commercial app gets the text
of the zone line from the control plane once `AsdamirVault_302` is applied there; a free app from the text script of this
release (it is in English until then). Then look for the old call in your own pages: `grep -rn "ToLocalTime()" src/<App>.Server`.

### `asdamir new app`: the Server's health probes

The generated Server answers three anonymous probes. `/health` and `/health/live` answer 200 as soon as the
process is up. `/health/ready` answers 200 once the Server has read its texts from the Gateway (Tools 2.38.0);
until then it answers 503, because every page would show its text keys. If the Gateway cannot be reached for a
minute, `/health/ready` answers 200 with the status *Degraded*: the Server then serves its own error page rather
than being kept out of service. A read that brings no text counts as failed (the Gateway was not reachable):
the Server asks again every few seconds, so one that started before its Gateway gets its texts as soon as the
Gateway answers. Point a load balancer's readiness probe and a start script's wait at
`/health/ready`, and its liveness probe at `/health/live`. (The Gateway's probes are `/gateway/health/live` and
`/gateway/health/ready`.)

### `asdamir new app`: single sign-on (Entra ID, ADFS / Active Directory)

From Tools 2.37.0 a generated app can sign its users in through the organization's identity provider — Microsoft
Entra ID, ADFS in front of an on-premises Active Directory, or any OpenID Connect provider — in **both modes**. It
is **off** (`Authentication:Mode = Forms`) until the app's settings switch it on:

| Setting | Value |
|---|---|
| `Authentication:Mode` | `Forms` · `Sso` (only the provider) · `Both` |
| `Authentication:Sso:Authority` | `https://login.microsoftonline.com/<tenant-id>/v2.0` (Entra ID) · `https://adfs.example.com/adfs` |
| `Authentication:Sso:ClientId` / `ClientSecret` | The app's registration at the provider (the secret kept encrypted) |
| `Authentication:Sso:RedirectUri` | `https://<server-address>/signin-sso` — register exactly this at the provider |
| `Authentication:Sso:DisplayName` | The button's text ("Sign in with Contoso") |
| `Authentication:Sso:Scopes` / `UserClaim` | `openid profile email` · `preferred_username` (or `upn`, `email`) |

- **Commercial:** the settings are the app's rows in AsdamirVault, edited on the console's App Config screen;
  AppManagement reads them at each sign-in. The Gateway relays `gateway/auth/methods`, `gateway/auth/sso/start` and
  `gateway/auth/sso/complete`; the provider's secret never leaves AppManagement. The user must hold a role on the
  app, as with a password.
- **Free:** the settings are rows of the app's own `AppConfigurations` (the migration
  `V…__freemode_single_sign_on.sql` adds them), read by the Gateway at start and every five minutes. The Gateway
  talks to the provider itself and links the person to a local user in `dbo.UserExternalLogins`.
- **Who gets in:** an existing user only — the first sign-in matches the provider's `UserClaim` to the user's e-mail,
  later ones use the provider's own id. Nobody is created. The provider is trusted for the second factor.
- **`Sso` mode** hides the password form. A password is refused for everyone in a commercial app (the console stays
  the way in) and for everyone but a user with the **Admin** role in a free app (its way back in when the provider
  is down).
- The Server keeps the sign-in's challenge in a protected cookie (`SsoBrowserState`) and answers the provider's
  return with a short page that navigates on — the session cookie is `SameSite=Strict`, and a plain redirect from
  the provider's site arrived without it (measured: the browser landed on `/login` again).

### `asdamir new app`: billing

`new app` takes an opt-in **`--billing`** flag (off by default). Without it a generated app is exactly as
before — not a single billing file is emitted. With it, the app gains an **end-user payment page** so an
app's own users can subscribe/pay:

```bash
asdamir new app MyApp --billing --yes
```

`--billing` works in **both** modes; the wiring differs:

- **Commercial (Model A)** — the billing data and the payment secret live centrally in AsdamirVault, scoped
  by the app's `AppId`, reached through AppManagement. The generated app never touches that DB and never holds
  the Paddle secret; its Gateway **proxies** `gateway/billing/*` → AppManagement.
- **Free (`--mode free`, Model B)** — self-contained: the Gateway serves billing **locally** from the app's
  **own** database via the open-core **`Asdamir.Payments`** package (`LocalDbBillingStore` + the Paddle/crypto
  rails + a local webhook). No control plane, no central secret — the app owns its own Paddle config.

`--billing` (commercial, Model A) emits three things, all fully conditional on the flag:

| Piece | Where | What it does |
|---|---|---|
| **Payment page** | `src/<App>.Server/Components/Pages/Payment.razor` (+ `.razor.css`) | The end-user checkout UI at `/billing`: lists plans, shows the current subscription, and starts checkout. Checkout **redirects to the tenant's Paddle hosted page** (pass-through Merchant-of-Record). If Paddle isn't configured yet, it shows a calm localized message (never a raw status code / crash). |
| **Gateway proxy** | `src/<App>.Gateway/Controllers/BillingController.cs` | Forwards `gateway/billing/*` → AppManagement's `api/admin/billing/*` (bearer forwarded; AppManagement resolves the app's `AppId` from the token's `app_code` claim). No DB, no secret here. |
| **Seed** | `db/admin-onboarding/seed_billing.sql` | The `billing.view` permission + Admin grant + the `/billing` nav menu row + `Billing.Page.*` / `Menu.Billing` localization (tr-TR / en-US / ru-RU) + the `Payment:Paddle:*` / `Payment:Crypto:*` config templates (secrets seeded **empty + encrypted** — set this app's own Paddle keys, then checkout goes live). |

Apply `seed_billing.sql` **after** the app is registered — it needs the app's `AppId` to exist. Each tenant
connects its **own** Paddle account (pass-through: the framework is not in the money path). The crypto rail
ships **default-off** with a TR-buyer geo-gate.

A billing write that goes through the proxy (subscribe, checkout, cancel) is recorded in the audit trail as
`billing.write`, against the operation it asked for (since Tools 2.54.0). Before that the entry
named no target, and the app's own generated test
`Every_audited_write_endpoint_whose_route_carries_a_value_names_its_target` failed in every commercial app
generated with `--billing`. **An app generated earlier:** add
`[<App>.Gateway.Audit.AuditAction("billing.write", "Billing", TargetRoute = "path")]` above `PostProxy` in
`src/<App>.Gateway/Controllers/BillingController.cs`; `asdamir app doctor` lists the file until it is there.

`--billing --mode free` (Model B) instead emits, into the app's **own** tiers (no control plane, no proxy):

| Piece | Where | What it does |
|---|---|---|
| **Payment page** | `src/<App>.Server/Components/Pages/Payment.razor` (+ `.razor.css`) | The same end-user page at `/billing` — here its `gateway/billing/*` calls are served **locally** by the Gateway (not proxied). |
| **Local billing API** | `src/<App>.Gateway/Controllers/BillingController.cs` + `BillingWebhookController.cs` | Serve plans/subscription/checkout/cancel + the Paddle webhook **locally**, backed by `Asdamir.Payments` (`LocalDbBillingStore` over the app's own DB, single-tenant). |
| **App-DB billing migrations** | `db/migrations/V*__freemode_billing_{schema,procs,seed}.sql` | The single-tenant billing tables + procs + a starter plan seed, applied by the app's own `asdamir db apply`. |

**Where a payer comes back to (`--mode free --billing`).** The Gateway accepts a checkout's `successUrl` and
`cancelUrl` only on the app's own address, the `App:PublicUrl` setting (scheme, host and port); anything else is
refused with `billing.return_address_not_allowed`. The generated Payment page sends neither. In a commercial app
the control plane makes the same check. Set `App:PublicUrl` to the public address when you deploy.

*An existing free app with billing (upgrade note):* `asdamir app doctor` lists the missing check. From a freshly
generated app of the same name and options copy `src/<App>.Gateway/Controllers/BillingController.cs` (or, if you
changed yours, the check at the top of `Checkout`, the `IsOwnAddress` method and the `IConfiguration` in the
constructor) and `tests/<App>.Gateway.Tests/BillingReturnAddressTests.cs`. If your page does send return
addresses, add the setting `App:PublicUrl` to `dbo.AppConfigurations` first — without it only a checkout without
addresses is accepted — and the text `error.billing.return_address_not_allowed` (three languages) from the fresh
app's `V…__freemode_billing_seed.sql`, in a new migration.

The free app reads its **own** `Payment:Paddle:*` config (user-secrets / env) — it never holds a central
secret. The Gateway pins `Asdamir.Payments` (published on nuget alongside Core/Data/Web).

### `asdamir new feature`

`new feature` is `new entity` **and** `new page` **and** the menu/permission seed in a single command —
the fast path when you want a complete, navigable CRUD feature rather than wiring the three steps by
hand. It locates the app from the nearest `.sln` and routes each part to the right project:

- **Entity → the Gateway/API project** (detected by its `Controllers/` or `db/migrations/`):
  `Domain/<Name>.cs`, `Dtos/<Name>Dto.cs`, `Repositories/I<Name>Repository.cs` + `<Name>Repository.cs`,
  `Services/I<Name>Service.cs` + `<Name>Service.cs`, `Controllers/<Plural>Controller.cs`,
  `Validators/<Name>DtoValidator.cs`, the create + sample-seed migrations, and the entity tests.
- **Page → the Server/UI project** (detected by its `Components/Pages/`): `Components/Pages/<Plural>List.razor`,
  `<Name>EditorDialog.razor`, and the UI tier's own `Dtos/<Name>Dto.cs` (layering — the page keeps its own DTO).
- **Menu/permission + localization seeds → `db/admin-onboarding/`**: `seed_menu_<plural>.sql` (a
  `<plural>.view` and a `<plural>.manage` permission, both granted to the Admin role + a guarded, AppId-scoped
  `dbo.Menus` row) and
  `localize_<plural>.sql` (the `Page.*` / `Field.*` / `Menu.*` keys in all three cultures).

| Option | Meaning |
|---|---|
| `<Name>` | PascalCase entity name (e.g. `Supplier`). |
| `--fields` / `-f` | `Name:type,...` — same syntax as `new entity`/`new page` (required). |
| `--route` / `-r` | Page route. Defaults to `/<plural-lowercase>`. |
| `--icon` / `-i` | Nav-menu icon for the generated menu row. Defaults to `list`. |
| `--policy` / `-p` | Authorization policy applied to the page. Defaults to `perm:<plural>.view` — the permission the feature's menu seed creates (Tools 2.55.0+; before, `AdminAccess` = any signed-in user). |
| `--namespace` / `-n` | Root namespace override (defaults to each project's namespace). |
| `--output` / `-o` | App root (nearest ancestor with a `.sln`). Defaults to the current directory. |
| `--gateway-dir` / `--server-dir` | Override the auto-detected Gateway / Server project directories. |
| `--no-db` | Scaffold files only — don't apply the entity migration (offline / CI / review-first). |
| `--apply` | **Require** the entity migration to be applied: with no resolvable app-DB connection the command exits `64` **before writing anything**, instead of falling back to files-only. Cannot be combined with `--no-db`. |
| `--connection`/`-c`, `--server`/`-S`, `--database`/`-d`, `--user`/`-U`, `--password`/`-P` | App-DB connection override (the same flags as `db apply`; defaults to the Gateway user-secret). |
| `--vault-connection` | AsdamirVault connection — applies the menu/permission + localization seeds to AsdamirVault too. |

**Two databases — the entity migration is applied by default, the vault seeds are opt-in:**

- The **entity migration** goes to the **app's own (business) DB** via the journaled `db apply` runner,
  **automatically** — the connection resolves from the Gateway user-secret (override with `--connection`
  or `-S`/`-d`/`-U`/`-P`). Pass **`--no-db`** to scaffold files only. If no connection is resolvable the
  migration is still generated and the command prints the `db apply` recovery line.
- The **menu/permission + localization seeds** go to **AsdamirVault** only when you pass
  `--vault-connection` (explicit — there is no connection guessing). Without it the seeds are still
  generated and the command prints how to apply them later.

> **In a free-mode app** (one generated with `new app --mode free`), `new feature` detects it and emits the
> menu/permission + localization seeds as ordinary migrations into the app's **own** `db/migrations`
> (`V*__freemode_menu_<plural>.sql` + `V*__freemode_localize_<plural>.sql`) instead of AsdamirVault scripts.
> They are applied by the app's normal `asdamir db apply` — **`--vault-connection` is not used** (there is no
> control plane). `new page` behaves the same way in a free app.

**Authorization:** the menu row is gated by the role-based `<plural>.view` permission; create, change and delete
need `<plural>.manage` as well ([below](#asdamir-new-feature-reading-and-writing-are-two-permissions-tools-2590)). The
seed grants both to the **Admin** role (which also holds `admin.access`, so admins see every menu). Other roles/users are
granted from the AppManagement UI — generation does not touch them.

**The permission is enforced, not only hidden (Tools 2.55.0+, Asdamir.Core 2.16.0+).** Until then
`<plural>.view` decided only whether the menu entry was shown: a signed-in user without it could open the
page by typing its address and call the API — list, change and delete. Now the generated page carries
`[Authorize(Policy = "perm:<plural>.view")]` (a user without the permission lands on the app's own
`/access-denied` page, in their language) and the generated controller carries the same policy (`403`).
`perm:<code>` is answered by `builder.Services.AddPermissionPolicies()` (Asdamir.Core), which both generated
`Program.cs` files call — nothing is registered per feature. `new entity` on its own keeps a plain
`[Authorize]` (it seeds no permission); pass `--permission <code>` to require one. In an app whose
`Program.cs` does not call `AddPermissionPolicies()` (generated by an earlier tool) the generator keeps the
old behaviour and prints what to add; `asdamir app doctor` lists the missing call. `audit permissions`
reads `Policy = "perm:X"` as a required permission, like `RequireClaim("perm", "X")`, in controllers and
pages. The free-mode Audit Trail page asks for `perm:audit.view` the same way, and the Payment page and its
Gateway endpoints (`--billing`) for `perm:billing.view`.

```bash
cd MyApp                                   # the app root — the entity migration is applied automatically
asdamir new feature Supplier \
  --fields "Name:string,Phone:string,Email:string" \
  --route /suppliers --icon truck \
  --vault-connection "Server=localhost;Database=AsdamirVault;User Id=sa;Password=<pwd>;TrustServerCertificate=True"
```

**Fail-fast:** if the entity step fails the page is **not** generated — fix the error and re-run
(generation is idempotent: existing files are skipped, never overwritten). "Fails" includes **the entity
files were written but its migration did not apply**: the command exits `1` and does not print
`✓ Feature … ready.` (a page over a table that does not exist is not ready). Under `--no-db` the closing line
reads `generated (files only — nothing was applied to a database)`. Afterwards, translate the
`tr-TR`/`ru-RU` values in `localize_<plural>.sql` (the generator seeds the English name as the default for
all three cultures). To undo a feature, see [`rollback`](#rollback).

**Restart the app when it's done.** `new feature` prints a single `↻ … ./restart-<app>.sh` reminder after it
applies the migration — the running app caches its menu/localization at startup, so the new page's menu won't
appear until you restart. (In commercial mode, apply the AsdamirVault seeds first, then restart.)

### `asdamir new feature`: reading and writing are two permissions (Tools 2.59.0)

A generated feature has two permissions, and a role gets them separately — on a free-mode app's own Roles page, on
AppManagement's Roles screen for every other app:

| Permission | Opens |
|---|---|
| `<plural>.view` | the menu entry, the page, the list and one record (`GET`) |
| `<plural>.manage` | create, change and delete (`POST` / `PUT` / `DELETE`) — **together with** `<plural>.view`; on its own it opens nothing |

The controller asks for `perm:<plural>.view` as a whole and its three write actions for `perm:<plural>.manage` as well;
the page shows New, Edit and Delete only to who holds it (hidden is not refused: the API answers `403`). The menu seed
creates both and gives both to the app's **Admin** role. The generated entity tests hold it: a reader lists and gets
`403` on every write, a holder of both writes, the write permission alone opens nothing.

The page reads the permission from the sign-in: who is given `<plural>.manage` while signed in sees the buttons after
the next sign-in (the API follows as soon as the token is renewed).

`new entity --permission orders.view` asks for `orders.manage` on the writes too; `--manage-permission <code>` names
another one, and a `--permission` that does not end in `.view` opens the writes as before. In a **free-mode** app a
feature may not be called `Setting`, `Text` or anything else whose permission one of the app's own pages already uses
(`settings.manage`): whoever held one would hold the other. It is refused (`64`, nothing written).

#### A feature generated before 2.59.0

Its files are yours and no command rewrites them: `<plural>.view` goes on opening the writes until you do the steps
below. **Do them in this order.** Everybody who holds `<plural>.view` today can write today; if the controller changes
first, all of them — the administrator included — lose that at once.

1. **Give `<plural>.manage` to every role that holds `<plural>.view`,** with a NEW script (the applied
   `seed_menu_<plural>.sql` is not edited). One line per feature. For an app managed by AppManagement, save it as
   `db/admin-onboarding/seed_manage_permissions.sql`:

   <!-- manage-permissions:sqlserver-vault -->
   ```sql
   DECLARE @AppId UNIQUEIDENTIFIER = (SELECT AppId FROM dbo.Apps WHERE Code = N'Shop');
   IF @AppId IS NULL THROW 51000, 'This app is not registered in this vault.', 1;
   DECLARE @Pages TABLE (ViewCode NVARCHAR(200), ManageCode NVARCHAR(200), Description NVARCHAR(200));
   INSERT INTO @Pages VALUES
     (N'orders.view', N'orders.manage', N'Create, change and delete on the Orders page');

   INSERT INTO dbo.Permissions (Name, Description, AppId)
   SELECT p.ManageCode, p.Description, @AppId FROM @Pages p
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Permissions x WHERE x.Name = p.ManageCode AND x.AppId = @AppId);

   INSERT INTO dbo.RolePermissions (RoleId, PermissionId)
   SELECT held.RoleId, m.Id
     FROM @Pages p
     JOIN dbo.Permissions v ON v.Name = p.ViewCode AND v.AppId = @AppId
     JOIN dbo.Permissions m ON m.Name = p.ManageCode AND m.AppId = @AppId
     JOIN dbo.RolePermissions held ON held.PermissionId = v.Id
    WHERE NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = held.RoleId AND x.PermissionId = m.Id);
   PRINT CONCAT(@@ROWCOUNT, ' role grant(s) added.');
   ```

   The same for a vault on **Oracle**:

   <!-- manage-permissions:oracle-vault -->
   ```sql
   DECLARE
     v_appId RAW(16);
     v_added NUMBER := 0;
   BEGIN
     SELECT AppId INTO v_appId FROM Apps WHERE Code = N'Shop';
     FOR p IN (
       SELECT N'orders.view' AS ViewCode, N'orders.manage' AS ManageCode, N'Create, change and delete on the Orders page' AS Description FROM dual
     ) LOOP
       INSERT INTO Permissions (Name, Description, AppId)
       SELECT p.ManageCode, p.Description, v_appId FROM dual
        WHERE NOT EXISTS (SELECT 1 FROM Permissions x WHERE x.Name = p.ManageCode AND x.AppId = v_appId);
       INSERT INTO RolePermissions (RoleId, PermissionId)
       SELECT held.RoleId, m.Id
         FROM Permissions v
         JOIN Permissions m ON m.Name = p.ManageCode AND m.AppId = v_appId
         JOIN RolePermissions held ON held.PermissionId = v.Id
        WHERE v.Name = p.ViewCode AND v.AppId = v_appId
          AND NOT EXISTS (SELECT 1 FROM RolePermissions x WHERE x.RoleId = held.RoleId AND x.PermissionId = m.Id);
       v_added := v_added + SQL%ROWCOUNT;
     END LOOP;
     DBMS_OUTPUT.PUT_LINE(v_added || ' role grant(s) added.');
   END;
   /
   ```

   Then, with the vault's connection in `ASDAMIR_VAULT_CONNECTION`:

   ```bash
   asdamir db apply --migrations db/admin-onboarding --file seed_manage_permissions.sql   # Oracle vault: --provider oracle
   ```

   **A free-mode app** has these tables in its own database, without `AppId`. Save the script as a migration with
   today's date, `db/migrations/V20260101120000__manage_permissions.sql`, and apply it with the app's others
   (`asdamir db apply --migrations db/migrations`):

   <!-- manage-permissions:sqlserver-free -->
   ```sql
   DECLARE @Pages TABLE (ViewCode NVARCHAR(200), ManageCode NVARCHAR(200), Description NVARCHAR(200));
   INSERT INTO @Pages VALUES
     (N'orders.view', N'orders.manage', N'Create, change and delete on the Orders page');

   INSERT INTO dbo.Permissions (Name, Description)
   SELECT p.ManageCode, p.Description FROM @Pages p
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Permissions x WHERE x.Name = p.ManageCode);

   INSERT INTO dbo.RolePermissions (RoleId, PermissionId)
   SELECT held.RoleId, m.Id
     FROM @Pages p
     JOIN dbo.Permissions v ON v.Name = p.ViewCode
     JOIN dbo.Permissions m ON m.Name = p.ManageCode
     JOIN dbo.RolePermissions held ON held.PermissionId = v.Id
    WHERE NOT EXISTS (SELECT 1 FROM dbo.RolePermissions x WHERE x.RoleId = held.RoleId AND x.PermissionId = m.Id);
   PRINT CONCAT(@@ROWCOUNT, ' role grant(s) added.');
   ```

   On **Oracle**:

   <!-- manage-permissions:oracle-free -->
   ```sql
   DECLARE
     v_added NUMBER := 0;
   BEGIN
     FOR p IN (
       SELECT N'orders.view' AS ViewCode, N'orders.manage' AS ManageCode, N'Create, change and delete on the Orders page' AS Description FROM dual
     ) LOOP
       INSERT INTO Permissions (Name, Description)
       SELECT p.ManageCode, p.Description FROM dual
        WHERE NOT EXISTS (SELECT 1 FROM Permissions x WHERE x.Name = p.ManageCode);
       INSERT INTO RolePermissions (RoleId, PermissionId)
       SELECT held.RoleId, m.Id
         FROM Permissions v
         JOIN Permissions m ON m.Name = p.ManageCode
         JOIN RolePermissions held ON held.PermissionId = v.Id
        WHERE v.Name = p.ViewCode
          AND NOT EXISTS (SELECT 1 FROM RolePermissions x WHERE x.RoleId = held.RoleId AND x.PermissionId = m.Id);
       v_added := v_added + SQL%ROWCOUNT;
     END LOOP;
     DBMS_OUTPUT.PUT_LINE(v_added || ' role grant(s) added.');
   END;
   /
   ```

   Nobody gained or lost anything yet. The script reports how many grants it added: at least one per feature (Admin).
2. **The controller** (`Controllers/<Plural>Controller.cs`): one line above each of the three write actions —

   ```csharp
   [HttpPost]
   [Authorize(Policy = "perm:orders.manage")]
   ```

   the same on `[HttpPut("{id:int}")]` and `[HttpDelete("{id:int}")]`, and on every action of your own that writes. The
   controller's `[Authorize(Policy = "perm:orders.view")]` stays; both are needed. If it is a bare `[Authorize]`, the
   feature is older than Tools 2.55.0: give it that policy first (`AddPermissionPolicies()` in both `Program.cs` files).
3. **The page** (`Components/Pages/<Plural>List.razor`). Put the New button in `@if (_canManage) { … }`, and the
   `<td>` that holds the row's buttons in another. In `@code`:

   ```csharp
   private bool _canManage;

   protected override async Task OnInitializedAsync()
   {
       _canManage = (await AuthState.GetAuthenticationStateAsync()).User.HasClaim("perm", "orders.manage");
       BuildColumns();
       if (!_canManage) _columns = _columns.Take(_columns.Count - 1).ToList();   // the buttons' column is the last one
       await ReloadAsync();
   }
   ```

   in place of the `OnInitializedAsync` that is there, and `private bool _isLoading = true;`.
4. **The tests.** Generate a scratch app of the same name, with a feature of the same name and fields, and take its
   `tests/<App>.Gateway.Tests/Entities/<Entity>Tests.cs`: `A_reader_lists_and_cannot_write` goes red on a write
   action without its line.
5. **Restart the app and sign in again** (a session that began before has no `<plural>.manage`). Then take
   `<plural>.manage` from the roles that should only read.

If a separation-of-duties rule names `<plural>.view` because it opened the writes, let it name `<plural>.manage`.

### `asdamir new entity` — runs from the app root, auto-applies the migration

`new entity` **runs from the app root** — you no longer `cd src/<App>.Gateway` first. It finds the Gateway
project itself (the nearest `.sln`, then `src/<App>.Gateway`) and writes the entity slice + create/sample-seed
migrations **there**. Running it from inside the Gateway directory still works (backward-compatible); pass
`--output` / `--gateway-dir` to point it elsewhere.

```bash
cd MyApp                                              # the app root — no cd into src/…
asdamir new entity Supplier --fields "Name:string,Phone:string"
```

By default it **also applies** the create + sample-seed migrations immediately, through the same journaled
`db apply` runner — resolving the connection from the **Gateway user-secret** `ConnectionStrings:Default`
(the same passwordless resolution as `db apply`; explicit `--connection`/`-S`/`-d`/`-U`/`-P` override it).
No `cd`, no separate `db apply` — the new table is ready when the command returns.

- **`--no-db`**: scaffold files only — don't touch SQL (offline / CI / review-first). It prints the exact
  `asdamir db apply --migrations <path>` line to run when you're ready.
- **No connection resolvable** (no secret set, no flags): the migration is still **generated** — the command
  prints the `db apply` recovery line instead of failing (never left blind). Pass **`--apply`** to make this
  case a usage error (`64`, nothing written) when the migration *must* reach the database.
- **The apply was attempted and failed** (server down, a bad login, a SQL error): the files are generated, the
  command says the table does not exist yet, and it exits **`1`** — not `0`.
- It does **not** create the database (the app DB already exists by the time you add entities). Idempotent:
  the journaled runner skips an already-applied migration.
- **After it applies, restart the app.** A running generated app **caches its DB-backed menu + localization +
  config at startup** and **registers new controllers at startup**, so a freshly-applied page/menu/field does
  **not** show until a restart. The command prints a reminder naming the app's own script
  (`↻ … ./restart-<app>.sh`); run it (don't hand-kill/re-run). This is the #1 cause of "I added a page but its
  menu didn't appear" — the DB is correct; the app is still serving its startup cache.

`asdamir db apply` isn't going away — it's what you run over the app's lifetime (a teammate clones the repo,
CI, prod). `new entity` just runs it **once** for you at generation.

**Validation is wired, and `NotEmpty` is only where "empty" is not a value.** The generated
`<Name>DtoValidator` is registered automatically (the Gateway scans the assembly for `IValidator<T>`) and the
controller runs it on create and update, returning its failures in the same `400` ValidationProblem as the
DataAnnotations ones. It used to be generated and never invoked. Its rules: a required `string` → `NotEmpty`
+ `MaximumLength(500)`; an optional `string` → `MaximumLength(500)`; a required `Guid` / `DateTime` →
`NotEmpty`. **No rule is emitted for `bool`, `int`, `long` or `decimal`** — `NotEmpty` rejects a type's
default, i.e. `false` and `0`, which are ordinary values (an inactive record, a zero quantity).

### `asdamir add field` — a PARTIAL operation

```bash
cd MyApp
asdamir add field Supplier --field "TaxNo:string?"
```

`add field` does three things and **says, on every run, what it did not do**:

| Done | Not done — until you do it, the new value is **dropped on every save** |
|---|---|
| `Domain/<Name>.cs` — the property | `dbo.<Plural>_Insert` / `_Update` — they take an explicit parameter list |
| `Dtos/<Name>Dto.cs` — the property + annotations | `Repositories/<Name>Repository.cs` — two anonymous parameter objects |
| an **idempotent** `ALTER TABLE` migration, applied unless `--no-db` | `Services/<Name>Service.cs` — three mappings; the validator |
| | the Server's own `Dtos/<Name>Dto.cs`, the page grid + editor dialog |
| | the `Field.<Name>.<Field>` localization key (3 cultures) |

The right-hand column is not patched on purpose: each is a file you are expected to have edited, and splicing
a parameter into a hand-tuned procedure or a column into a hand-arranged grid is the kind of edit that is
right nine times and silently wrong the tenth. The command prints the exact edit for each place under a
`⚠️ NOT UPDATED` banner. (The previous text told you to extend the repository's "SELECT / INSERT / UPDATE
column lists" — the generated repository has none, it calls stored procedures.)

The migration is guarded (`IF COL_LENGTH(N'dbo.<Plural>', N'<Field>') IS NULL`) so re-applying it is a no-op,
and a non-nullable column's default is a **named** constraint (`DF_<Plural>_<Field>`). `rollback` does not
remove `add field` migrations.

On an app whose own database is **Oracle** the migration is a PL/SQL block that asks the catalog
(`USER_TAB_COLUMNS`) before it runs `ALTER TABLE <Plural> ADD (…)`, so it is a no-op the second time too. A
required number or flag defaults to `0`, a required time to the current UTC time, a required identifier to a
new one per row; a required **text** is refused (exit `64`, nothing written) because Oracle has no empty text
to give the existing rows. The "not updated" list names the Oracle spelling (`p_<Field> IN <type>`).

Exit codes: `0` (patched; the ALTER applied, or nothing was attempted), `1` (the ALTER was attempted and
**failed** — the code now has a property the table has no column for), `64` (usage).

### `asdamir new page` — the list

The page lists with `AsdamirGrid` and its column model (since Tools 2.52.0): a search box over every column, a
click on a heading sorts by that column (a second click turns it round), paging, and an **Export** menu — copy,
CSV, Excel, print, PDF — of the rows the search left, without the actions column. A date leaves as a date and a
number as a number. The app's export observer records each export in the audit trail as `data.export` (the
page, the way it left, how many rows). The two row icons (edit, delete) show what they do on hover.

A field is written in **two** places on the page: its cell in `<RowTemplate>` and its column in `BuildColumns()`
(`@code`), in the same order — a column gives the heading, the sort, the search and the export; the cell gives
what the row shows. Add or remove a field in both.

A page generated by an earlier version keeps its own header and search box and has no export; the tool does
not rewrite a page you may have edited. To give it one, make these edits by hand (measured on a page generated
by Tools 2.51.0, in a commercial and in a free-mode app — the page is the same file in both: after steps 1–5
the app builds, its tests and the four audits pass and the page has its columns, search and export; after
steps 6–7 the page differs from a newly generated one in comments and in two details that change nothing a
user sees — the old New and Refresh buttons keep their `disabled="@_isLoading"`, and a new page marks its
five buttons with `data-action="new"` / `"reload"` / `"edit"` / `"delete"`, which a browser test can pick them
by; add the markers if you write such tests):

1. On `<AsdamirGrid …>`: `Items="@Filtered"` becomes `Items="@_items"`, `ShowSearch="false"` is removed, and
   `Columns="@_columns" ShowExport="true" ExportFileName="<plural>"` is added.
2. Remove `<HeaderTemplate>…</HeaderTemplate>` (the columns give the header).
3. Remove the page's own `<input type="search" …>`, the `_search` field and the `Filtered` property (the grid
   searches its columns).
4. Add `_columns` and `BuildColumns()` to `@code` — generate a page with the same `--fields` in a scratch app
   and copy the block; its last column is the actions column, `Exportable = false`.
5. Call it first: `OnInitializedAsync()` becomes `{ BuildColumns(); return ReloadAsync(); }`.
6. The grid now draws a toolbar of its own (search, export), so the page's `<div class="asd-toolbar">` is a
   second row above it. Remove that `<div>` and put its two buttons (New, Refresh) into a `<Toolbar>…</Toolbar>`
   as the grid's first child. The grid is not drawn when the list could not be read, so give the error panel a
   Refresh button of its own: `<div class="asd-form-actions"><button type="button" class="asd-btn"
   @onclick="ReloadAsync">@L["Common.Refresh"]</button></div>` under the error text.
7. Optional: the two row icons show what they do on hover with `title="@L["Common.Edit"].Value"` /
   `title="@L["Common.Delete"].Value"` beside their `aria-label`.

### `asdamir new page` — localization, menu & permission seeds

Besides the page and its editor dialog, `new page` writes two idempotent, AppId-scoped SQL seeds under
`db/admin-onboarding/`:

- `localize_<plural>.sql` — `Page.<Entity>.Title` (the list), `Page.<Entity>.Item` (one record, in the editor's
  and the delete dialog's title — since Tools 2.49.0), one `Field.<Entity>.<Field>` per field, and the
  `Menu.<Slug>` label, in all three cultures. The list shows a number in the reader's culture: a whole number
  with group separators, a decimal with two to four places.
- `seed_menu_<plural>.sql` — a `<plural>.view` and a `<plural>.manage` permission (open and read · create, change
  and delete), both granted to the Admin role, and a guarded `dbo.Menus`
  row (so the page appears in the nav for users who may view it). `--icon` sets that row's icon.

In the page's table the text and guid cells carry `class="cell-long"` (Tools 2.35.1, the theme rule of
Asdamir.Web 2.20.0): a long value with no space in it wraps instead of widening the table past the window.
Number, date and yes/no cells keep one line. A page generated by an earlier tool gets it by adding the class
to those `<td>`s.

`new page` **runs from the app root** — it finds the Server project itself (the nearest `.sln`, then
`src/<App>.Server`); running from inside the Server directory still works. Apply **both** seeds against
**AsdamirVault** (not the app's own DB) after generating — the same place `register_<app>.sql` runs.
(`new feature` with `--vault-connection` applies them for you.)

> **In a free-mode app**, `new page` emits the menu/localization seeds as ordinary app-DB migrations and
> **applies them automatically** (resolving the Gateway user-secret, like `new entity`) — pass **`--no-db`**
> to scaffold files only.

**Nullable fields.** The grid and the editor are null-safe for every supported type: a `bool?` renders through
`== true` and binds its switch through a small bridge property, a `DateTime?` is formatted with `?.ToString`.
(A page over a `bool?` or `DateTime?` field used not to compile.)

**The page reads a current token on every call.** It takes the `access_token` claim from the authentication
state — which the generated Server keeps renewed (see
[session lifetime](#asdamir-new-app-free-vs-commercial-mode)) — and, if there is none, sends the browser to
`/logout` rather than calling the Gateway anonymously.

Exit codes: `0`, `1` (free mode: the seed apply was attempted and **failed**), `64` (usage).

## `audit-lint`

`audit-lint` scans source for the framework's anti-pattern rule set (sync-over-async, silent failures, leaked API surface, unsafe defaults, …) and **fails on any error/warning**. Run it locally before pushing (CI runs it too when enabled).

```bash
dotnet run --project src/Asdamir.Tools -- audit lint --path src --min-severity warning
dotnet run --project src/Asdamir.Tools -- audit lint --path AppManagement/src --min-severity warning
# or both trees in one run (Tools 2.36.1+; a file reachable from both is read once):
dotnet run --project src/Asdamir.Tools -- audit lint --path src --path AppManagement/src
```

`--path/-p` is **repeatable** (Tools 2.36.1+), like `audit permissions` and `audit seeds` — before, a second
`--path` was a usage error, so the four audit commands needed two different command lines.

Exit codes: `0` (clean — no finding at or above `--min-severity`), `1` (findings — **fails the build**),
`64` (usage — see [Exit codes — NORMATIVE](#exit-codes-normative-and-the-same-model-for-every-command)).

> This line is new in **`1.6.0`**, and it was written **before** the behaviour was made to match it. Until
> then `audit lint` — the most-run gate in the repository — was the only one whose exit codes were **not
> documented anywhere**, while `1` was in practice returned both for real findings and for a mistyped flag.
> Writing down what it did would have made that official; the contract above is what it *should* do, and the
> code now does it.

### What the rules see — and what they used not to

| Rule | Change |
|---|---|
| **AUD001** (`HttpClient`), **AUD002** (`SqlConnection`) | Also match an **object initializer** (`new HttpClient { … }`, including one that starts on the next line) and **target-typed** construction (`HttpClient c = new(…)`, `private readonly SqlConnection _c = new();`). Only `new X(` used to match. `HttpClientHandler`, `SqlConnectionStringBuilder` and factory calls are not matched. |
| **AUD005** (polling loop) | Matches a `while (…) { … }` / `do { … }` whose body contains a `Task.Delay` with a **literal** delay, across lines and nested blocks. A configured period (`Task.Delay(_interval, ct)`) is not matched. |
| **AUD010** (fail-open authorization) | Matches an authorization flag set to `true` **inside a `catch` block** (with or without an exception declaration or a `when` filter). |
| **AUD014** (icon button) | New in Tools 2.58.0: an `asd-iconbtn` button or link that draws its own `<svg>`, or uses a character as a picture (✕, an emoji). Use `<AsdamirRowIcon Name="RowIcon.Delete" />` from Asdamir.Web 2.24.0. |
| every rule | A first-line `// <auto-generated>` comment **no longer exempts the file.** |

**AUD005 and AUD010 could never fire.** Both were written as multi-line patterns and matched one line at a
time, so on normally formatted code they reported zero for as long as the gate existed — indistinguishable
from a clean tree. They, and the two widened rules, are now matched over the whole file, and every rule
(AUD001–AUD014) has a test that plants its violation and a set of look-alikes that must stay quiet.

The `// <auto-generated>` skip was a universal off-switch: any file, hand-written or not, opted out of every
rule with one comment line that nobody greps for. Generated code is still code that ships — if a template
emits an anti-pattern, the template is what gets fixed.

### Suppressing a finding

- Single line: `// audit-lint:ignore AUDxxx` on the line the finding is reported on (for a construct that
  spans lines, the line where it **starts**) — leave a comment explaining *why*.
- Whole file: a comment line that begins with `audit-lint:skip-file`, anywhere in the file. This is the only
  file-level opt-out.

Suppressions are deliberate and reviewable; prefer fixing the finding.

## `audit localization` — the localization gates (AUD015 + AUD019)

A whole class of "raw localization key shows on screen" bugs comes from a `L["X"]` in code whose key was
never seeded — or seeded in fewer than all three cultures (`tr-TR`/`en-US`/`ru-RU`). It falls through
silently to the raw key on the UI, and there is no compiler error for it. `audit localization` is the
**static** gate that closes this: it cross-checks every localization key **used** in `.razor`/`.cs` code
against every key **seeded** in the tree. It carries two rules:

| Rule | Asserts | Fails when |
| ---- | ------- | ---------- |
| **AUD015** — completeness | the key is seeded **somewhere**, in all three cultures | no seed at all, or fewer than three cultures across the whole corpus |
| **AUD019** — SQL backing (since Tools `1.4.6`) | that seed is a **SQL** seed, in all three cultures | the key resolves only from the **in-memory mirror**, or its SQL seed covers fewer than three cultures |

```bash
dotnet run --project src/Asdamir.Tools -- audit localization --path src --min-severity warning
dotnet run --project src/Asdamir.Tools -- audit localization --path . --format json
```

**What it collects.**

- **Used keys** — `L["Key"]` and localizer indexers (`Localizer["Key"]` / `_localizer["Key"]` /
  `localizer["Key"]`) in `.razor`/`.cs`.
- **Seeded keys → cultures** — from every `localize_*` / `register_*` / `seed_*.sql` and any `.sql` under a
  `db/admin-onboarding/` or `db/migrations/` directory, **plus** localization seed code (files whose path
  contains `Localization`, e.g. `AppAdminOnboarding.sbn`, `UiLocalization.cs`), in **both** SQL spellings:
  - the **tuple** form — `(N'Key', N'tr-TR', N'…')` in a `VALUES` list (a `@Seed` table variable, a
    `MERGE … USING (VALUES …)`, an `INSERT … VALUES`);
  - the **EXEC** form (since Tools `1.4.6`) — `EXEC dbo.LocalizationResource_UpsertValue …`, both the
    AsdamirVault arity `(@appId, @key, @category, @culture, @value)` and the single-tenant free-mode arity
    `(@key, @category, @culture, @value)`, named **or** positional; plus the legacy migration-001 proc
    `EXEC dbo.Localization_Upsert @Key=…, @Culture=…`.

  …and the in-memory dictionary literals (`["Key"] = "…"`) in that same seed code. An in-memory-seeded key
  counts as satisfying **all three** cultures for **AUD015** — the framework rule requires the in-memory seed
  to mirror the DB seed. The two corpora are kept **separate** internally, though, because an in-memory entry
  is not interchangeable with a SQL seed — that is what **AUD019** checks (below). Note that a SQL tuple
  inside a `.sbn` seed **template** counts as SQL backing (it renders into SQL that `db apply` runs); only a
  `["Key"] = "…"` dictionary literal is the in-memory mirror.

  The proc **arguments are lexed, not regexed** (shared `SqlTextScanner`), so a comma inside a value
  (`N'Sayfa 1, 2 / 3'`) cannot shift the argument positions, and an `EXEC` sitting inside a `--` or `/* … */`
  comment is never counted. Before `1.4.6` the gate matched the tuple form **only**, so every key seeded
  exclusively through an upsert proc was wrongly reported as "never seeded": **276 keys across 20
  AsdamirVault migrations** — the whole billing surface, the audit action labels, the agent-audit ledger.
  Write **new** seeds in the canonical form only — see [`audit seeds`](#audit-seeds-the-seed-form-gates-aud018-aud017).

**Seed auto-discovery (since Tools `1.4.2`).** A Model-A (central-model) app keeps its central seeds under
`db/admin-onboarding/*.sql` at the **repo root** — *outside* a `--path src` scope. So in addition to
`--path`, seed sources are also discovered from the **repo root** (the nearest `.git` ancestor of `--path`;
if there is none, auto-discovery is skipped and only `--path` is used). The **usage** scan stays
`--path`-scoped — only seed *discovery* widens. The widening is **visible**, never silent: the summary
prints `N seed source(s) (+M auto-discovered outside --path)`. The upshot: **`--path src` and `--path .` now
agree** — you no longer have to remember to scan from the root to avoid phantom "never seeded" errors on
central keys.

**What it catches.**

- A used static key with **no** seed anywhere → **ERROR** ("the raw key will render on screen").
- A used static key seeded in **fewer than all three** cultures → **ERROR** (lists the missing cultures).
- A **dynamic** key — `L[$"Prefix.{x}"]` or `L[variable]` — → **INFO** (never an error; the runtime
  value-set can't be resolved statically). For an interpolation, the literal prefix is reported so you can
  eyeball the value-set. Suppress the info once you've verified the set is fully seeded.

Seeded-but-**unused** keys are intentionally *not* flagged (shared chrome like `Common.*` is broad).

### AUD019 — an in-memory mirror does not substitute for a SQL seed

AUD015 compares against the **merged** corpus, in which an in-memory entry looks exactly like a real SQL
seed. So a key can be green **purely because it is mirrored into the in-memory seed**
(`UiLocalization.cs` and its siblings) while the SQL migration the **live database** actually runs is
missing it, or has it in fewer than three cultures. The in-memory seed is the `Persistence:UseInMemory`
mirror for tests and demos — it is **not** what `asdamir db apply` runs. Production then renders the raw
key or a blank, with a green gate.

**AUD019** closes exactly that direction: every key used in code must have a **SQL** seed in all three
cultures. The in-memory mirror is required **in addition**, never **instead** (the framework rule that the
two must mirror each other is unchanged — this adds a requirement, it does not replace one).

Two failure kinds, deliberately distinguished because they have different fixes:

```
[ERROR] AUD019: localization key SQL backing (an in-memory mirror is not a SQL seed)
    src/Pages/Orders.razor:14
      localization key 'Page.Orders.Title' has NO SQL seed — it resolves only from an in-memory seed
      (the `Persistence:UseInMemory` mirror), which is NOT what `db apply` runs. …
    src/Pages/Orders.razor:21
      localization key 'Field.Orders.Quantity' is SQL-seeded only in [tr-TR, en-US]; missing [ru-RU] in
      SQL. An in-memory seed covers the gap, so AUD015 is green — but the live database is short those
      cultures and will render the raw key there. …
```

**No overlap with AUD015, by construction.** A key seeded **nowhere** is already AUD015's "used but never
seeded", so AUD019 stays quiet for it — one key, one finding, one fix. AUD019 fires exactly on the keys
AUD015 lets through. Dynamic keys (`L[$"Prefix.{x}"]`) are skipped by AUD019 (AUD015 already reports them
as INFO).

**The honest scope limit — read this before quoting the gate.** AUD019 covers **statically resolved keys
only**. A key built at runtime is invisible to it, and the nav menu is exactly that case: `NavMenu.razor`
derives its label key from the row's Url (`"Menu." + slug`), so **no** localization gate — not AUD015, not
AUD019 — sees a nav label. That is a real hole, not a technicality: `Menu.UserAppRoles` lives in the
in-memory mirror with no SQL seed either gate recognises, and both are green on it. A second such entry,
`Menu.Systemreports`, advertised a key `AsdamirVault_043` had deliberately DELETED from SQL — and it was
found by reading the file, not by a gate. **A green `audit localization` therefore means "every statically
resolved key has a three-culture SQL seed" — it does not mean "every string the UI can render is seeded."**

A second, related limit: the gates model a seed as an **insert/upsert only**. A migration that **deletes** a
key (`AsdamirVault_043` removed `Menu.Systemreports` with the feature) or **renames** one
(`AsdamirVault_077`: `Menu.EntUserAppRoles` → `Menu.UserAppRoles`) changes the effective key set, and no rule
follows that chain — so a key can read as "seeded" from a migration that later removed it. Both limits are
tracked as a Faz 2 item in the roadmap; neither is closed today.

**No suppression, no allowlist — deliberately.** Unlike AUD015 there is no `// audit-lint:ignore AUD019`
and no `packaging/seed-form-allowlist.txt` entry: the offending set across the whole repo is **empty**, and
a new key has no legitimate reason to live only in the mirror. (A usage line already carrying
`// audit-lint:ignore AUD015` drops out of the *usage* corpus entirely, so it is out of scope for both
rules — that filter is shared, not an AUD019 escape hatch.)

**Why it was added while reporting zero.** The offending set is empty *today*, so the rule landed as a
no-op — which is precisely the cheapest moment to add it: adding it later would first require a cleanup
migration. And today's zero is the result of a **fix**, not of discipline — it was **186 keys** before the
Tools `1.4.6` AUD015 EXEC-form repair, and without a gate the count climbs straight back. AUD018 does not
cover this: **AUD018 constrains the seed's *form*, AUD019 asserts the seed's *existence*.**

**Zero-seed guard.** If the scan finds **no** seed sources under `--path` **nor auto-discovered from the
repo root** (e.g. you point it at a code-only folder outside any git repo — seeds live elsewhere), it prints
a notice and exits `0` rather than reporting every used key as unseeded (that would be a false alarm).

Options mirror `audit lint`: `--path/-p` (repeatable since Tools 2.36.1 — used keys are read under every path,
seeds under every path and each one's repo root; default cwd), `--min-severity/-s` (`info`|`warning`|`error`,
default `warning` — AUD015 emits Info and Error, AUD019 Error only, so `warning` gates exactly on the
errors), `--format/-f` (`text`|`json`), `--include-tests`. Suppress an AUD015 usage line with
`// audit-lint:ignore AUD015` (leave a comment why); skip a file with `audit-lint:skip-file`. JSON findings
carry a `ruleId` of `AUD015` or `AUD019`.



## `audit permissions` — the permission/policy-completeness gate (AUD016)

A Gateway defines authorization policies like `RequireClaim("perm", "reconciliation.run")`. The app-login
JWT carries the signed-in user's **role codes** (e.g. `Admin`) **plus** the fine-grained **permission
codes** their roles grant (e.g. `reconciliation.run`), one per `perm` claim. A policy that requires a
`perm` value which is **neither a seeded permission code nor a role code** can never be satisfied → every
request `403`s, **silently** — and tests that inject claims directly never notice. `audit permissions` is
the **static** gate that closes this (rule **AUD016**): it cross-checks every `perm` value **required** by
a policy in `.cs` code (`RequireClaim("perm", "X")` / `HasClaim("perm", "X")`, including inside a
`RequireAssertion(ctx => …)`) — and, since Tools 2.55.0, every permission policy named on an attribute in
`.cs` **or `.razor`** (`[Authorize(Policy = "perm:X")]`) — against the codes the tree's SQL seeds **supply** — the `Name`s inserted into
`dbo.Permissions` plus the role codes in `dbo.Roles` / `dbo.UserAppRoles`.

```bash
# Point one --path at the policies (src) and one at the seeds (db):
dotnet run --project src/Asdamir.Tools -- audit permissions --path src --path db
asdamir audit permissions --path . --format json
```

A required `perm` found in **neither** the supplied permission codes nor the role codes is an **AUD016
error**:

```
[ERROR] AUD016: permission/policy completeness
    src/App.Gateway/Program.cs:128
      Gateway policy requires perm 'reconciliation.typo-run' but no seed defines it as a permission or
      role code — the app-login token can never carry it (guaranteed 403). Seed it in dbo.Permissions
      (+ grant it to a role) or fix the policy.
```

`--path/-p` is **repeatable** — pass it once per tree so the policies (`src`) and the seeds (`db`) both
fall under the scan; the supplied codes are unioned across all paths. The SQL scan is deliberately
**tolerant/over-collecting** (it recognizes the `MERGE … USING (VALUES …)` / `INSERT … VALUES` / table-var
shapes by collecting every literal in a file whose **code** mentions the table) — a false *supplied* only
ever makes a perm look OK, never wrongly fails one. Options: `--format/-f` (`text`|`json`),
`--include-tests`. Suppress a policy line with `// audit-lint:ignore AUD016` (leave a comment why); skip a
file with `audit-lint:skip-file`.

**SQL comments are not code (since Tools `1.4.6`).** The seeded codes are read with a real T-SQL scanner,
not a literal regex: `--` line comments and (nestable) `/* … */` block comments are stripped **before**
anything is collected, and an apostrophe inside a literal is escaped by **doubling** it (`N'the agent''s
ledger'` is one literal, not two). This matters in both directions. Before the scanner, one unpaired
apostrophe in prose — `catalogue's`, `it's`, a `don't` next to a `VALUES` row — shifted literal pairing for
the **rest of the file**, so (a) genuinely seeded permissions went missing and a correct policy was flagged,
and (b) — the dangerous half — **comment prose was collected as a seeded code**, letting a policy that no
seed backs pass the gate and 403 every user in production with a green build. Consequences you can rely on
now: a permission mentioned **only** in a comment (`-- TODO: seed 'x.write'`) does **not** count as
supplied, a seed tuple that is **commented out** does not count as applied, and a file that merely *names*
`dbo.Permissions` in a header comment contributes nothing.

Exit codes: `0` (no findings — the gate is green; every required perm is supplied), `1` (at least one
AUD016 finding — this **fails the build**), `64` (usage — see [Exit codes — NORMATIVE](#exit-codes-normative-and-the-same-model-for-every-command)). Run it alongside `audit lint`,
`audit localization` and `audit seeds` before a push.

## `audit seeds` — the seed-form gates (AUD018 + AUD017)

The two gates above answer *"is this seeded?"* by **reading SQL as text** — and twice in a row they went
blind because the SQL was written in a spelling they did not recognise: an apostrophe in a comment shifted
AUD016's literal pairing, and the `EXEC …_UpsertValue` form was invisible to AUD015 across **276 keys**.
Both were fixed by teaching the scanner, but that is an infinite race: a third spelling always exists.
`audit seeds` ends it from the other side by constraining the **input**. It carries two rules: **AUD018** — a
localization seed may be written in exactly ONE approved way — and **AUD017** ([below](#aud017-a-permission-grant-may-not-be-a-like-pattern)),
the same principle applied to permission grants. Anything else fails the build.

```bash
dotnet run --project src/Asdamir.Tools -- audit seeds --path AppManagement/db --path src
```

A write inside a routine's body is the writer's own implementation and is not a seed. In a SQL Server script
the routine is its batch (`GO`); in an Oracle script (Tools 2.39.1+) it is the PL/SQL unit, which ends at a
line holding only `/` — so `CREATE OR REPLACE PROCEDURE … /` is exempt and a raw write after that line is not.

**The canonical form** — a `@Seed` table variable of `(N'Key', N'<culture>', N'Value')` tuples, fed through
`dbo.LocalizationResource_UpsertValue`:

```sql
DECLARE @Seed TABLE ([Key] NVARCHAR(200), [Culture] NVARCHAR(20), [Value] NVARCHAR(MAX));
INSERT INTO @Seed ([Key],[Culture],[Value]) VALUES
    (N'Page.Title', N'tr-TR', N'Başlık'),
    (N'Page.Title', N'en-US', N'Title'),
    (N'Page.Title', N'ru-RU', N'Заголовок');
-- … cursor over @Seed …
EXEC dbo.LocalizationResource_UpsertValue @appId = @SelfApp, @key = @Key,
     @category = N'UI', @culture = @Culture, @value = @Value;
```

**Why this one and not a plain tuple `INSERT`/`MERGE`.** The proc is not a stylistic wrapper: it maps the
SelfApp GUID to `AppId = NULL` (the console scope) before the MERGE, and it owns the table shape
AppManagement evolves. A raw `MERGE dbo.LocalizationResource … VALUES (@SelfApp, …)` writes the GUID
*literally*, and the row is then invisible to the console's `AppId IS NULL` read path — a silent,
data-level divergence, not a style nit. So the mandate is **tuples fed through the proc**: the tuples make
the rows machine-readable as a *set*, the proc keeps the scoping semantics. `AsdamirVault_128` and every
scaffold template (`AppAdminOnboarding.sbn`, `PageLocalization.sbn`, `BillingSeed.sbn`, the free-mode
variants) are already written this way — the rule codifies the existing house form, it does not invent one.

**Two violations:**

| Violation | Why it fails |
|---|---|
| an ad-hoc `INSERT`/`MERGE`/`UPDATE` straight at `dbo.LocalizationResource` | bypasses the proc's `AppId` mapping — the row can land in a scope nothing reads |
| one `EXEC …_UpsertValue` **per row** with the key as an inline literal | the rows are a list of statements, not a data set — unreadable to any tool that does not know the proc's parameter order (exactly how 276 keys hid from AUD015) |

A `SELECT` from the table is fine, and a raw write **inside a stored-procedure body** is exempt — the
canonical writer is itself a `MERGE` on the table, and T-SQL requires `CREATE PROCEDURE` to open its batch,
so the exemption is decided per batch.

### AUD017 — a permission grant may not be a `LIKE` pattern

Same command, same idea applied to **authorization**. A grant written as

```sql
JOIN dbo.Permissions p ON p.Name LIKE N'%.read'      -- ❌ AUD017
```

does not say what it grants. The set is whatever the catalogue holds when the statement runs, so **both**
directions are silent: add a permission next year whose code ends in `.read` and it is granted to that role
retroactively — nobody edited a grant, no review saw it, and AUD016 cannot cross-check it because a wildcard
supplies **no names**; conversely a permission that does *not* match is never granted, which surfaces as a
403 nobody wrote down (`ent.agentaudit.verify` does not end in `.read`). A grant is an authorization
decision, so it must be a reviewable list:

```sql
WHERE p.Name IN (N'ent.agentaudit.read', N'ent.agentaudit.verify')   -- ✅
```

**AUD017 reads `.cs` as well as `.sql`, and it had to.** The rule was built for SQL and was blind to C#, so
the in-memory stores kept doing exactly what it forbids:

```csharp
["AppAdmin"] = catalogue.All.Where(p => p.EndsWith(".read")).ToArray()   // ❌ AUD017
```

That is the same authorization decision, written in another language. When a ledger permission ending in
`.read` was later added to the catalogue, it joined that role **retroactively and silently** — a grant the
database has never held. *A gate built in one language and left absent in another is not a gate.*

The C# check is narrow on purpose: it fires only on a LINQ filter (`Where`/`Any`/`All`) whose predicate uses
`EndsWith` / `StartsWith` / `Contains` **and** whose receiver is named after permissions, a catalogue or a
grant. Filtering file paths or culture codes by suffix is ordinary code and is not flagged — a rule that
produces noise gets suppressed, which is worse than no rule. Write the list:

```csharp
["AppAdmin"] = ["appconfig.read", "apps.read", "audit.read", /* … */]   // ✅
```

The rule fires only on a **statement that writes** `dbo.Permissions` or `dbo.RolePermissions` while
containing a `LIKE`. A read-path `SELECT … WHERE Name LIKE @Category + '%'` in a lookup proc is legitimate;
a write to a *different* table that merely JOINs `dbo.Permissions` (e.g. the `dbo.UserMenuPermissions`
capability computation) is not a grant; a `LIKE` against an audit search or `sys.sql_modules` is irrelevant.
Two applied migrations are grandfathered: **`AsdamirVault_003`** (the original "AppAdmin gets every `%.read`"
bootstrap grant — the rule's namesake) and **`AsdamirVault_060`** (a one-off `ent.%` prefix-strip rename;
the pattern is the point of that migration, but it is still a pattern reaching into the permission table, so
it is listed rather than carved out of the rule).

**There is no inline suppression — deliberately.** Every other rule takes `// audit-lint:ignore AUDxxx`;
these two do not. An applied migration is immutable (see the migration-immutability rule in `CLAUDE.md`),
so the only legitimate exemption is a *pre-existing* file, and that belongs in a reviewed, commented
allowlist — **`packaging/seed-form-allowlist.txt`**, same idiom as `packaging/removed-public-types.txt`:
one `<RULE>  <repo-relative path>` per line, `#` comments, every entry stating why it is exempt. A **new**
seed has no opt-out: canonical form, or the build fails. The allowlist currently grandfathers **63 applied
AsdamirVault migrations** — 61 for AUD018 in two eras (002–077, written before the proc existed; 093–129,
per-row `EXEC`s) and 2 for AUD017 (003, 060). Because those files are frozen, the list can only shrink; when
a later migration supersedes one, the gate prints `NOTE — allowlist entry no longer matches anything` and the
line is deleted.

Options: `--path/-p` (repeatable), `--format/-f` (`text`|`json`), `--include-tests`, `--allowlist <file>`.
Exit codes: `0` (clean), `1` (findings — **fails the build**), `64` (usage — see
[Exit codes — NORMATIVE](#exit-codes-normative-and-the-same-model-for-every-command)).

## `audit verify-archive` — verify a folded agent-audit segment, offline

Unlike every other `audit` subcommand, this one is **not a build gate**. It is the tool a third party runs on
an **exported agent action ledger archive** — with **no AppManagement, no database, no network and no
commercial licence**.

When a closed range of the [agent action ledger](fundamentals/agent-audit.md) is *folded*, those rows leave the
live database and survive only as an archive ([Archive Format v1](fundamentals/agent-audit-archive-format-v1.md)
— a ZIP holding `manifest.json` + `segment.ndjson`). If the only thing able to check that archive were the
closed component that produced it, the assurance would collapse to *"trust the vendor"*, and a system's own
clean report about itself is not audit evidence. So the verifier lives in **`Asdamir.Core` (open core, LGPL)**
and this command is its front end.

```bash
# UNANCHORED — proves the archive has not been altered; proves nothing about where it came from
asdamir audit verify-archive --path ./segment.zip

# ANCHORED — additionally proves these rows ARE the segment folded from that ledger
asdamir audit verify-archive --path ./segment.zip --expected-digest <FoldSegmentDigest from the tombstone>

# machine-readable
asdamir audit verify-archive --path ./unpacked-dir --json
```

`--path` takes either the `.zip` container or a **directory** holding the two entries.



The rule fires only on a **statement that writes** `dbo.Permissions` or `dbo.RolePermissions` while
containing a `LIKE`. A read-path `SELECT … WHERE Name LIKE @Category + '%'` in a lookup proc is legitimate;
a write to a *different* table that merely JOINs `dbo.Permissions` (e.g. the `dbo.UserMenuPermissions`
capability computation) is not a grant; a `LIKE` against an audit search or `sys.sql_modules` is irrelevant.
Two applied migrations are grandfathered: **`AsdamirVault_003`** (the original "AppAdmin gets every `%.read`"
bootstrap grant — the rule's namesake) and **`AsdamirVault_060`** (a one-off `ent.%` prefix-strip rename;
the pattern is the point of that migration, but it is still a pattern reaching into the permission table, so
it is listed rather than carved out of the rule).

**There is no inline suppression — deliberately.** Every other rule takes `// audit-lint:ignore AUDxxx`;
these two do not. An applied migration is immutable (see the migration-immutability rule in `CLAUDE.md`),
so the only legitimate exemption is a *pre-existing* file, and that belongs in a reviewed, commented
allowlist — **`packaging/seed-form-allowlist.txt`**, same idiom as `packaging/removed-public-types.txt`:
one `<RULE>  <repo-relative path>` per line, `#` comments, every entry stating why it is exempt. A **new**
seed has no opt-out: canonical form, or the build fails. The allowlist currently grandfathers **63 applied
AsdamirVault migrations** — 61 for AUD018 in two eras (002–077, written before the proc existed; 093–129,
per-row `EXEC`s) and 2 for AUD017 (003, 060). Because those files are frozen, the list can only shrink; when
a later migration supersedes one, the gate prints `NOTE — allowlist entry no longer matches anything` and the
line is deleted.

Options: `--path/-p` (repeatable), `--format/-f` (`text`|`json`), `--include-tests`, `--allowlist <file>`.


## `audit verify-archive` — verify a folded agent-audit segment, offline

Unlike every other `audit` subcommand, this one is **not a build gate**. It is the tool a third party runs on
an **exported agent action ledger archive** — with **no AppManagement, no database, no network and no
commercial licence**.

When a closed range of the [agent action ledger](fundamentals/agent-audit.md) is *folded*, those rows leave the
live database and survive only as an archive ([Archive Format v1](fundamentals/agent-audit-archive-format-v1.md)
— a ZIP holding `manifest.json` + `segment.ndjson`). If the only thing able to check that archive were the
closed component that produced it, the assurance would collapse to *"trust the vendor"*, and a system's own
clean report about itself is not audit evidence. So the verifier lives in **`Asdamir.Core` (open core, LGPL)**
and this command is its front end.

```bash
# UNANCHORED — proves the archive has not been altered; proves nothing about where it came from
asdamir audit verify-archive --path ./segment.zip

# ANCHORED — additionally proves these rows ARE the segment folded from that ledger
asdamir audit verify-archive --path ./segment.zip --expected-digest <FoldSegmentDigest from the tombstone>

# machine-readable
asdamir audit verify-archive --path ./unpacked-dir --json
```

`--path` takes either the `.zip` container or a **directory** holding the two entries.

### The two claims, never blurred — read this before quoting a result

An archive can attest to **two different things**, and a tool that reports one tick for both is lying:

| | Claim | Provable from the archive alone? |
|---|---|---|
| **A** | This archive has not been altered since it was written. Every row's `RowHash` re-derives **from its own columns**, the links hold, the sequence is dense. | **yes** |
| **B** | These rows genuinely **are** the segment folded out of a particular live ledger. | **no** |

The proof of **B** is the **`FoldSegmentDigest` recorded on the tombstone in the live ledger** — a value the
archive cannot produce for itself (if it could, a forged archive could produce it too). Pass it as
`--expected-digest`. **The `SegmentDigest` inside `manifest.json` is NOT an anchor**: it is derived from the
very rows it accompanies, so an attacker who rewrites the rows simply recomputes it.

So without `--expected-digest` the command reports **`INTERNALLY_CONSISTENT` — UNANCHORED**, never `VERIFIED`,
and both the text and the `--json` output state A and B **separately** (`provesNotAltered` / `provesAnchored`).
Same discipline as the ledger's three-valued `ChainStatus`, where `Degraded` is never rendered as success: do
not dilute the green.

### Exit codes — NORMATIVE

This table is the **single, normative** statement of the contract. A third party's audit script may rely on
it. It is stated **exhaustively**: the command emits these values and **no others**.

| Code | Outcome | Meaning |
|---:|---|---|
| `0` | `VERIFIED` | internal checks pass **and** the supplied digest matches — A **and** B |
| `1` | `INTERNALLY_CONSISTENT` | internal checks pass, **no** digest supplied — A only, **unanchored** |
| `2` | `DIGEST_MISMATCH` | internal checks pass, the supplied digest does **not** match — these rows are not that segment |
| `3` | `BROKEN` | an internal check failed — the archive is altered or corrupt (the finding names the `SeqNo`) |
| `4` | `FORMAT_ERROR` | the shape or version was not understood — **nothing was checked** |
| `64` | usage error | the command was **invoked wrongly**. No archive was judged |

**The rule, in one sentence: `0`–`4` are claims about an archive, and nothing else may occupy them.** Every
invocation that produces no such claim exits `64` — a typo'd or unknown flag, a missing or empty `--path`, an
option given without its value, a stray argument, a malformed `--expected-digest`, a path that does not
exist, and **`--help` / `--version` as well**.

Help and version are included **against the usual convention that `--help` exits `0`**, and the reason is the
whole point of the band: on this command `0` does not mean *the program ran*, it means *this archive is
unaltered and anchored to the ledger it claims to come from*. Help cannot borrow that code. (Nothing else in
the CLI is affected — the rule is scoped to `verify-archive`, where an exit code is evidence.)

`FORMAT_ERROR` sits inside the band even though it reports no verdict, because it is still a statement about
the archive — *this file was refused* — whereas `64` says nothing about any archive at all.

Codes `0`–`4` are identical to the specification's own reference fixture, so a script wired to one
implementation behaves the same against the other.

> **Fixed in `Asdamir.Tools 1.5.1`.** In `1.5.0` the invocations that `System.CommandLine` answered *before*
> the handler ran leaked into the band: a typo'd flag exited `1` (`INTERNALLY_CONSISTENT`) and `--help` exited
> `0` (`VERIFIED`). A script could therefore log a verification result for a command that verified nothing. If
> you are pinned to `1.5.0`, treat any exit code as trustworthy **only** when the command also printed a
> verdict line; upgrading is the real fix.

### What it actually checks

It **re-derives**; it never re-hashes what it was handed. Each row carries the canonical prefix that was hashed
when it was written, and the verifier rebuilds that prefix **from the row's own columns** before comparing —
because hashing the stored prefix would be circular: someone who edits a projection column (`AgentId`,
`ActionType`, `TargetId`, …) and leaves the prefix and hash alone would pass. That circularity is exactly why
the ledger's in-database check is *partial* by construction, and the archive layer must not import it.

Output is **English only**, deliberately: a verification finding is evidence quoted in an audit, and a message
that reads differently depending on the reader's locale is a finding two people cannot compare.

You do not have to use this command at all — [Archive Format v1](fundamentals/agent-audit-archive-format-v1.md)
and [Canonicalization v1](fundamentals/agent-audit-canonicalization-v1.md) are normative and complete, and the
[golden vectors](fundamentals/agent-audit-golden-vectors-v1.json) let you check your own implementation before
pointing it at real data. That it is *optional* is the point.

## `audit verify-signatures` — check agent signatures in a live ledger

```bash
asdamir audit verify-signatures --connection "<AsdamirVault connstr>" [--app-code <Code>] [--tenant <id>]
```

On an Oracle vault add `--vault-provider oracle` (Tools 2.47.0); the connection string is then an Oracle one,
from `--connection` or `ASDAMIR_VAULT_CONNECTION`.

**Fixed in Tools 2.47.0 — upgrade before trusting an INVALID from an older version.** An agent signs its
record in the version-1 layout, whatever version the ledger stores the row in. Until 2.47.0 this command
rebuilt the signed bytes in the ROW's version, so on a ledger that writes version 2 (what a new installation
does, and any installation set to it) **every correctly signed record was reported as INVALID** and the
command exited `1`. The console's own signature column was not affected. Nothing in the ledger was wrong and
nothing needs repairing: run the command again with 2.47.0.

Verifies the signatures of the agent-action records in the live ledger against the registered public keys,
and reports four states separately — **valid**, **unsigned**, **not checked** (the signing key is unknown,
expired or revoked: a skip, not a pass) and **INVALID**. It also lists records that are unsigned although the
agent held a usable key at the time (a stripped signature leaves every chain hash intact, so nothing else can
see it); those are reported, not counted as failures.

It is separate from [`audit verify-archive`](#audit-verify-archive-verify-a-folded-agent-audit-segment-offline)
on purpose: the archive format's specification says a conforming verifier must not treat the signature fields
as evidence, and identifying a signer needs the key registry, which lives in the database and not in the
archive.

Exit codes: `0` (no invalid signature), `1` (**at least one INVALID signature**), `64` (usage — including a
ledger that could not be read: nothing was verified). Before this release the command exited `0` even when it
printed invalid signatures; see
[a failed step is a result](#a-step-that-was-attempted-and-failed-is-a-result-1-never-0).

## `localization verify` — live apply-drift

`audit localization` catches keys missing from the **seed files**. It cannot catch a key that *is* in a
seed file but was **never applied** to the running database (someone forgot to `db apply`) — the seed looks
correct in the repo, yet the raw key still renders live. `localization verify` closes that gap: it collects
the `(key, culture)` pairs the tree's SQL seeds **define** (same parser as `audit localization`), queries the
live `dbo.LocalizationResource` for the app, and **diffs** the two.

```bash
# Resolve the AppId from the app's Code:
asdamir localization verify --path . --server localhost --database MyAppDb \
  --user <login> --password <pwd> --app-code MyApp

# …or pass the AppId directly, and a full connection string:
asdamir localization verify --path . --connection "<connstr>" --app-id <guid>
```

Options: `--path/-p` (where the seed files are), the connection flags copied from `db apply`
(`--connection/-c`, `--server/-S`, `--database/-d`, `--user/-U`, `--password/-P`), one of `--app-code` /
`--app-id`, and `--format/-f`. A **live connection is required** (never a silent skip), as is one of
`--app-code`/`--app-id`. It reports **unapplied** pairs (a seeded `(key, culture)` not present live — the
drift you're hunting; apply the missing migration) and exits non-zero when any are found.

## `db apply`

A small, **journaled** migration runner. It applies the `*.sql` scripts in a directory in filename
order, **exactly once each** — applied migrations are recorded in `dbo.__SchemaMigrations`, so re-runs
skip what's already applied (incremental, restart-safe deploys; a migration that isn't itself
idempotent is never re-executed). Each file is split into batches on `GO`. No outer transaction is
imposed (some migrations manage their own `BEGIN TRAN` and some carry DDL that can't run in a
transaction); a migration is journaled only after all its batches succeed, so a partial failure is
retried on the next run.

- **`GO` is split the way `sqlcmd` splits it.** `GO 5` repeats the preceding batch five times (it used to be
  sent to the server as text); a `GO` line inside a `/* … */` comment or inside a multi-line `'…'` string
  literal is **not** a separator (it used to cut the comment/literal in half); `GO -- note` is.
- **One apply at a time per database.** The run takes a session-owned application lock
  (`sp_getapplock`, resource `asdamir:db-apply`). A second `db apply` against the same database waits for
  it (up to 60 s) and then sees the journal the first one wrote, instead of both executing the same
  not-yet-journaled migration.
- **A script that leaves a transaction open is a failure.** If a file ends with `@@TRANCOUNT > 0` (a
  `BEGIN TRAN` with no `COMMIT`), it is rolled back, **not** journaled, and the run exits `1`. Its journal row
  used to be written *inside* that open transaction and vanish with it when the connection closed, while the
  run reported the migration applied. A batch that fails after its own `BEGIN TRAN` is likewise rolled back
  explicitly.
- **It says where it is about to apply, and why.** Before the first migration: `Target: database '<db>' on
  '<server>' — connection from <source>` (the command line, the Gateway user-secret **with the project path
  it was read from**, or the environment variable) and the migrations directory.

```bash
# Preferred — no SQL password on the command line: set the Gateway user-secret once, then apply.
# db apply resolves ConnectionStrings:Default from the Gateway user-secret (see "Connection resolution" below).
asdamir db apply --create-database --migrations db/migrations

# Or pass connection details explicitly (SQL auth):
asdamir db apply --server localhost --database MyAppDb \
  --user <login> --password <pwd> --create-database --migrations db/migrations

# Or a full connection string (e.g. from a secret); on Windows you may omit --user for integrated auth:
asdamir db apply --connection "<connstr>" --migrations db/migrations
```

Options: `--connection/-c` (full string, wins over the parts), `--server/-S`, `--database/-d`,
`--user/-U` + `--password/-P` (SQL auth — omit for Windows integrated), `--migrations/-m`,
`--create-database`, `--provider` (`sqlserver`, the default, or `oracle` — see below), `--file` (one script — see
next). If an already-applied migration's file content later changes, the runner warns and
**does not** re-run it — add a new migration instead.

### `db apply`: two apps on one vault

The scripts of `db/admin-onboarding` go to the one AsdamirVault, and every app has files of the same names. They are
recorded as `<app code>/<file name>` (Tools 2.58.0); the code is the one the folder's scripts name. A row an older tool left
under the bare file name counts as this app's when the content is the same. When it differs, nobody can tell whose it was: the
script is **not** applied and the run says `NOT APPLIED`. If this app never had it, apply it with `--file <name>`.

### `db apply`: one script (`--file`)

`--file <name>` applies one script of the directory and leaves the others alone — not run, not journaled:

```bash
asdamir db apply --migrations db/admin-onboarding --file seed_app_texts.sql
```

It is for `db/admin-onboarding` of an app that is registered already. The runner knows only the scripts in the
database's journal, so a registration script that was run another way (`sqlcmd`, SSMS) is new to it, and applying the
folder would run it again, with its placeholder secret and the starter administrator. Give the file's name exactly as
the folder spells it, not a path. A name the folder does not have, or an empty value, ends with exit `64` and the list
of scripts, before connecting. The script is journaled as usual: a second run skips it, and so does a later run of the
folder. Both providers. For an app's own `db/migrations` run the folder: its scripts depend on their order.

### Oracle (`--provider oracle`)

The same runner for an Oracle schema (Oracle Database 23ai and later; Tools 2.39.0). **It is the runner:** apart from a
commercial app's registration script ([`--vault-provider oracle`](#asdamir-new-app-an-asdamirvault-on-oracle-vault-provider),
Tools 2.40.0), the scripts of generated apps are SQL Server scripts today — an Oracle schema of your own is
built from scripts you write.

```bash
export ConnectionStrings__Default='User Id=<user>;Password=<pwd>;Data Source=//<host>:1521/<service>'
asdamir db apply --provider oracle --migrations db/migrations/Oracle
```

- **Connection:** a full `--connection`, or the fallbacks described below. `--server`, `--database`, `--user`,
  `--password` and `--create-database` are refused (exit `64`): an Oracle "database" is a schema, and it exists
  once a DBA has created its user. The account needs `CREATE SESSION`, `CREATE TABLE` and whatever the scripts
  create (`CREATE PROCEDURE`, `CREATE TRIGGER`, `CREATE SEQUENCE`), and a quota on its tablespace.
- **A script is written the way SQL\*Plus reads it**, so it can also be run by hand: a plain statement ends
  with `;`; a PL/SQL unit — a procedure, function, trigger, package, type, or a `BEGIN`/`DECLARE` block — ends
  with a line that holds only `/`. A `;` or `/` inside a string literal (also `q'[…]'`), a comment or a quoted
  name ends nothing. `SET …` lines (`SET DEFINE OFF`) are skipped, a `PROMPT` line is printed. A PL/SQL unit
  with no `/` line fails the script before any of it runs.
- **Journal:** `SchemaMigrations` (file name, SHA-256, time). A script's own row changes and its journal row
  are committed together; a failing statement rolls the script's uncommitted rows back and the run exits `1`
  naming the file, the statement and its line. Oracle commits a statement that changes the schema at once, so
  such a statement before the failure stays — write scripts so they can be run again (`CREATE TABLE IF NOT
  EXISTS`, `CREATE OR REPLACE`, `MERGE`).
- **A procedure that does not compile fails its script.** Oracle answers "created" for it. After each script
  the runner recompiles what is invalid and reads the schema's compile errors; any error — named with its
  object and line — fails the script and it is not journaled. (An object may be created before something it
  calls in the same script.)
- **One apply at a time per schema:** a second connection holds a lock on `SchemaMigrationLock` for the whole
  run; a second `db apply` waits up to 60 s. No grant is needed for it.
- **What a script writes with `DBMS_OUTPUT.PUT_LINE` is printed**, like `PRINT` on SQL Server.

**Connection resolution (passwordless-friendly).** When you pass **no** connection details at all (no
`--connection` / `--server` / `--database` / `--user` / `--password`), `db apply` falls back — in this order
— to:

1. the **Gateway project's user-secret** `ConnectionStrings:Default` — the `*.Gateway.csproj` of the app that
   **owns** `--migrations` (found by walking up, **never above the nearest `.sln` / `.git`**) and its
   `<UserSecretsId>` store, then
2. the **`ConnectionStrings__Default` environment variable**.

**An app's `db/admin-onboarding` folder is the exception (since Tools 2.43.1).** Its scripts are for
AsdamirVault, and the Gateway's `ConnectionStrings:Default` names the app's **own** database — so for that
folder the user-secret is never read. The vault comes from the **`ASDAMIR_VAULT_CONNECTION`** environment
variable (else `ConnectionStrings__Default` from the environment), or from `--connection`; with none of them
the command stops (exit 64) and says so. Before 2.43.1, on an app whose Gateway secret was set, the documented
`db apply --migrations db/admin-onboarding` ran the registration against the app's own database, where it
failed on the first missing vault table and registered nothing.

**The lookup is bounded by the app root.** It used to walk all the way to the file-system root and adopt the
first `*.Gateway.csproj` under any ancestor's `src/` — so `db apply` run on a folder with no Gateway of its
own (the control-plane migrations, a loose folder of scripts) could pick up a **different app's** connection
string and apply the migrations to that app's database. With no `.sln`/`.git` above the folder at all, only
the folder itself is examined; an app with more than one `*.Gateway.csproj` resolves to nothing (pass explicit
flags) rather than to "the first one found".

**So a command with no password in it is possible for any database**, the control plane's included:

```bash
export ConnectionStrings__Default="<connection string, read from a secret store>"
asdamir db apply --migrations <migrations folder>
```

The `Target:` line printed before anything is applied names the database and says the connection came from
the environment. The "Provide --database …" error names this variable since Tools 2.9.1.

**What a script prints is shown (Tools 2.9.1+).** Lines a migration or script writes with `PRINT` appear
indented under its file name. Before, `db apply` dropped them — a script could report "the app already has a
DIFFERENT key - left unchanged" and the run read as a plain success.

**The migrations directory is not searched recursively.** A migrations root can hold one folder per database
dialect (`MSSQL/`, `Oracle/`), and recursing would run every dialect's scripts against SQL Server. When the
directory holds no `*.sql` directly, the error lists its sub-folders with their script counts and the path to
pass — for the control-plane migrations that is `--migrations AppManagement/db/migrations/MSSQL`.

It prints which source it used. This is what lets `asdamir db apply --create-database --migrations
db/migrations` run with **no SQL password on the command line** once you've set the secret (see the free
quick-start above — the same flow works in commercial mode too). Any explicit flag always takes precedence
over the fallback.

## `rollback`

The inverse of [`new feature`](#asdamir-new-feature) — removes a generated feature across **code, the app
DB, and AsdamirVault**. It is **destructive** and, by default, **interactive**: it inventories exactly what
exists (by the entity's name + plural — no broad globbing, scoped by name and `AppId`), prints it, and asks
`[y/N]` before touching anything.

What it can remove:

- **Code** (whichever files exist): the Gateway slice (`Domain`/`Dtos`/`Repositories`/`Services`/
  `Controllers`/`Validators`), the Server page (`<Plural>List.razor` + `<Name>EditorDialog.razor` + its DTO),
  the entity tests, the create/seed migrations, and the `localize_`/`seed_menu_` seeds.
- **App DB** (only with a connection): `DROP TABLE dbo.<Plural>` + its five generated CRUD procedures
  (`<Plural>_GetById|_List|_Insert|_Update|_Delete`) — **only when this entity created that table** (see
  below) — and the matching `dbo.__SchemaMigrations` journal rows, in one transaction.
- **AsdamirVault** (only with `--vault-connection`): the `<plural>.view` and `<plural>.manage` permissions, their menu row(s), role
  grants, and user-menu permissions — AppId-scoped (the confirmation screen's counts too), in FK order, in
  one transaction. An app code that is not registered in that vault is reported as such.

**It drops only a table this entity created.** The table name is just the plural of the entity name, so it can
coincide with a table the framework owns: in a `--billing` app, `rollback Invoice` used to drop the billing
`dbo.Invoices` (likewise `Plan`, `Subscription`, `User`, `Role`, `Menu`). Two conditions must now both hold:
the table is **not** framework-owned, **and** there is evidence the entity's own migration created it — its
`*__create_<plural>.sql` file on disk, or a journal row recording it. Otherwise the table is **kept**, the
confirmation says why, and the `DROP TABLE` to run by hand (if it really is yours) is printed. A
framework-owned table is kept whatever evidence exists — for such a name the entity's `CREATE TABLE` was
skipped by its `IF OBJECT_ID` guard, so the table that exists is the framework's.

```bash
asdamir rollback Supplier \
  --output . \
  -S localhost -d AppDb -U sa -P <pwd> \
  --vault-connection "Server=localhost;Database=AsdamirVault;User Id=sa;Password=<pwd>;TrustServerCertificate=True"
```

Options: `<Name>`, `--output`/`-o` (app root), `--gateway-dir`/`--server-dir` (overrides),
`--connection`/`-c` or `--server`/`-S`+`--database`/`-d`+`--user`/`-U`+`--password`/`-P` (app DB),
`--vault-connection` (AsdamirVault), `--yes`/`-y` (skip the prompt — for scripts).

**Conditional & safe:**

- It removes only what's actually there (a missing table skips the `DROP`).
- **Databases first, code files last.** Each database step is one transaction; if one fails — or a connection
  you gave cannot be reached — the command stops with **every code file still on disk** (including the
  create-migration that proves the table is this entity's), so you can simply run it again. The order used to
  be files-first, which left a failed run with the table still there and the evidence for dropping it gone.
- **Code is deleted** (after confirmation, once the database steps succeeded); the **DB** step runs only with a
  connection and the **Vault** step only with `--vault-connection` — a missing connection is reported as
  **skipped, never silently dropped** (re-run later with the connection to finish).
- **`add field` migrations are NOT rolled back** (`*__add_<field>_to_<plural>.sql`) — they're listed as a
  warning to handle by hand.
- It warns that if other code still references `<Name>`, that code may stop compiling.

> **Free-mode apps:** `rollback` detects free mode and tears the feature down **symmetrically over the app
> connection** (there is no control plane). It removes the code — **including** the
> `V*__freemode_{menu,localize}_<plural>.sql` seed migrations — drops the app-DB table + its create/seed
> journal rows, and, with a connection, also removes the free-mode **menu, both permissions, role grants,
> localization keys** and the freemode seed-journal rows from the app's **own** database (single-tenant, in
> FK order, one transaction). `--vault-connection` is not used in free mode (there is no AsdamirVault).

### `rollback app`

The **symmetric inverse of [`new app`](#asdamir-new-app-free-vs-commercial-mode)** — tears down a whole generated app, not just one
feature. Like the feature rollback it is **destructive** and **interactive by default**: it shows EXACTLY what
will be removed (the full directory path + the server/database name + the vault app code) and asks `[y/N]`
before touching anything. Works in **both** modes (detected from the app).

What it removes:

- **Directory** — the generated app root (the ancestor/child dir whose `<Name>.sln` exists; requiring that
  `.sln` is the guard against deleting the wrong directory), removed recursively.
- **App database** — `DROP DATABASE [<Name>]` (the app's OWN DB — free **or** commercial; name defaults to the
  app name, override with `--database`). Kicks open connections first (`SINGLE_USER WITH ROLLBACK IMMEDIATE`).
  The connection resolves in the **same order as `db apply`** (reusing its resolver): explicit `--connection` →
  `-S/-d/-U/-P` flags → the **Gateway user-secret** (`ConnectionStrings:Default`, the value `new app` wrote). So
  `rollback app <Name>` with **no flags** drops the DB just like `db apply` with no flags applies to it — no
  orphan DB left behind. The secret is read **before** the directory is deleted (it holds the id); the
  confirmation shows the server + database (never the password).
- **App registration in AsdamirVault** (commercial only, with `--vault-connection`) — purges the app's `dbo.Apps`
  row + ALL its AppId-scoped rows (users/roles/menus/permissions/config/localization/logs/audit) via the existing
  `dbo.App_Purge` proc (FK-safe, one transaction). This removes the app's **registration**, **not** the
  AsdamirVault database itself (which is never dropped). A **free** app has no registration, so this line is
  hidden entirely in free-mode teardown — **and** when the mode can't be determined (the app directory is already
  gone), unless you pass `--vault-connection` explicitly (then it's shown + acted on, in any mode).

```bash
asdamir rollback app CustomerOrders \
  --output ~/src/asdamirgenerated \
  -S localhost -U sa -P <pwd> \
  --vault-connection "Server=localhost;Database=AsdamirVault;User Id=sa;Password=<pwd>;TrustServerCertificate=True"
```

Options: `<Name>`, `--output`/`-o` (the app's parent dir OR the app dir itself), `--connection`/`-c` or
`--server`/`-S`+`--database`/`-d`+`--user`/`-U`+`--password`/`-P` (app DB), `--vault-connection` (commercial),
`--yes`/`-y` (skip the prompt).

**Fail-closed & idempotent:**

- It **NEVER** drops a protected database — `AsdamirVault`, `master`, `model`, `msdb`, `tempdb` are refused;
  and `App_Purge` refuses the self-app (`EnvironmentName='Self'`, i.e. AppManagement itself).
- Each step is conditional: a missing directory / database / registration is reported as **"already gone"**,
  never an error (re-run any time).
- **The directory is removed LAST** — after the database drop and the vault purge. It holds the Gateway
  project the connection is resolved from; it used to be deleted first, so a drop that then failed left an
  orphan database and nothing to re-run the command from. A failed step now exits `1` with the directory
  intact.
- The **DB** drop runs when a connection resolves (flags **or** the Gateway user-secret); the **vault** purge
  runs only with `--vault-connection`. When neither resolves, the step is **skipped and reported** (with how to
  supply it), never silently dropped.
- It's a subcommand, so the bare `rollback <Feature>` form is unaffected (only a feature literally named
  `app` is shadowed by `rollback app`).

## `app remove-administration`

```bash
asdamir app remove-administration [--path <app folder>] [--app-code <code>] [--vault-provider sqlserver|oracle]
```

For a normal app that still has the Users and Roles pages of Tools 2.55.0 to 2.57.0 (new ones do not). It writes
`db/admin-onboarding/remove_administration_<app>.sql` for the app's vault product and lists the files to delete and the
command that applies the script. **It deletes no file and opens no database.** `--app-code` is the app's code in the
vault when it differs from the app's name. Exit `64`, nothing written: not a generated app, a free-mode app (its pages
are how it is managed), an invalid code.

The script removes, for that one app: the menus `/users` and `/roles` with their menu-permission rows, every grant of
`users.manage` and `roles.manage`, and the two permissions — in one transaction, and prints how many of each. It
touches no user, no role, no other permission, no other app. It can run again (it then removes nothing; `db apply` skips
a script it has applied). It stops
without a change when the code is not registered, and when another menu of the app uses one of the two permissions or
hangs under one of the two pages: decide about that menu in AppManagement first. A menu at `/users` or `/roles` behind
a permission of the app's own is left, and said so; so is a separation rule that names one of the two codes.

## `app register`

Registers a managed app into a company's AppManagement database — an `Apps` row, **not** a new
database — by calling the running AdminConsole.Api (`POST /api/admin/apps`). Auth and at-rest
secret encryption are delegated to the API, so the CLI stays credential- and crypto-free.

```bash
asdamir app register \
  --api https://admin-api.example.com/ \
  --token <SuperAdmin JWT from an authenticated console session> \
  --code acme.portal \
  --display-name "Acme Portal" \
  --gateway-url https://gw.acme.example.com/ \
  --client-secret <client_credentials secret> \
  [--environment Production]
```

Exit codes: `0` ok · `1` API/HTTP error (401/403/unreachable/non-2xx) · `64` usage (see [Exit codes — NORMATIVE](#exit-codes-normative-and-the-same-model-for-every-command)). The
company is taken from the token's `company` claim. See the AppManagement console's multi-company (firma) operation.

## `app doctor` — what an older app is missing

A fix made in a template reaches only the apps generated afterwards. `app doctor` tells an app generated by
an earlier tool what it lacks compared with what this tool generates today:

```bash
asdamir app doctor                      # in the app's root (the folder holding src/ and the .sln)
asdamir app doctor --path ../Orders     # or point at it
```

It is **read-only**. It generates a reference app with the same name, mode and options into a temporary
folder — through the very code path of `new app`, so there is no hand-kept list of "known fixes": what the
current templates produce *is* the list — and compares:

| Section | What it reports |
|---|---|
| **MISSING FILES** | A framework-owned file the current tool generates and the app does not have (audit plumbing, the session store, the token-renewing state provider, the client-settings controller, …). |
| **MISSING SECURITY VALUES** (Tools 2.14.1) | A value the template marks as required and the app's same file lacks — a call can be there with the wrong value, which the wiring check cannot see. Today: the Server's `frame-ancestors 'none'` and `ContentSecurityFrameAncestorsPolicy = null`, the test host's never-resolving addresses (`Server=smoke.invalid`, `https://appmanagement.invalid/`), and a commercial Gateway's `ISessionCutoffs.IsEnded(` check. A value left only in a comment does not count. Since Tools 2.19.2 two values are marked in generated files an app may edit, which are not compared whole: the new-password field of the Gateway's `AuthController` carrying no fixed length rule (the app's password policy decides, in the caller's language) and the change-password page sending the user's language. |
| **MISSING WIRING** | A call the current `Program.cs` makes and the app's does not: `app.UseX` / `app.MapX`, `.AddX(…)`, the session cookie being given the app's own name. A call that is only in a comment does not count. Only the call's NAME is compared, not its arguments — that is what the section above is for. **The validator scan (Tools 2.18.2+)** is reported here too, though it is a `foreach` and not a call: a Gateway without it compiles and passes its tests while every controller receives an empty validator set, so its validators never run. It is reported only for a Gateway that has a validator (`AbstractValidator<…>`) or asks for one (`IValidator<…>`); `AddValidatorsFromAssembly…` counts as the same wiring. |
| **ROUTES NOT SERVED** | A `gateway/…` route the app's Server calls and its Gateway has no route for. The caller usually falls back to a default without an error, so nothing shows until someone looks for the behaviour. |
| **FILES TO REMOVE** (Tools 2.58.0) | A normal app's own Users and Roles pages, their controller, tests and seed: such an app is managed in AppManagement ([`app remove-administration`](#app-remove-administration)). A page of yours with one of those names that does not ask for `users.manage` / `roles.manage` is not listed. |
| **MISSING BROWSER HELPERS** | A `window.asd…` helper the current `App.razor` defines and the app's does not. |
| **PACKAGE PINS BEHIND** | An `Asdamir.*` package pinned below what this tool pins. |
| **DIFFERENT FROM THE CURRENT TEMPLATE** | A framework-owned file that is not what the tool generates today. The template moved on, or the file was changed on purpose — diff it against a freshly generated one. The comment lines at the very top of a file are not compared: they carry the generation date, or an app's own note about a hand port. |
| **NOT CHECKED** (Tools 2.14.1) | Code lines of the current `Program.cs` files that the app's do not contain and that no check above covers. Information, **never a failure** (not even with `--strict`): an app's `Program.cs` is its own. It is there so that "nothing is missing" is not read as "nothing differs". |

Which files are "framework-owned" is recorded by the generator itself: since Tools 2.6.0 every generated app
carries `.asdamir/template.json` (the tool version, the mode, and the list of those files). An app without it
is reported as *generated with: unknown* and compared the same way.

**Exit codes:** `0` — nothing is missing; `1` — something is; `64` — usage (the folder is not an app). A file
that merely *differs* does not fail unless you pass `--strict`: the command cannot know whether a difference
is neglect or a decision.

**Accepting a finding on purpose.** Copy its line from the report into `.asdamir/doctor-accepted.txt`,
followed by ` # ` and the reason:

```text
src/Orders.Gateway/Controllers/BackgroundRunsController.cs :: the current tool generates this file; the app does not have it # jobs are started through our own api/shipments endpoint
```

An accepted finding is listed and not counted. A line with no reason is ignored, and a line that no longer
matches any finding **fails** — the list can only stay as long as what it excuses.

### A mobile app (Tools 2.26.0)

Pointed at an app from `asdamir new mobile` (a `src/<Name>.Mobile.Shared` project, no Gateway or Server),
`app doctor` generates a reference **mobile** app with the same name and namespace and reports:

| Section | What it reports |
|---|---|
| **SECURITY ADVISORIES SILENCED** | A `NuGetAuditSuppress` the app carries and the current template does not. An accepted risk has a reason that can expire — the mobile template suppressed the SQLite advisory GHSA-2m69-gcr7-jv3q until a fixed version shipped, and it did. |
| **PACKAGE PINS MISSING OR BEHIND** | Every package pin of the current template — not only `Asdamir.*` — that the app lacks or holds lower (the SQLitePCLRaw pins that close CVE-2025-6965). |
| **MISSING FILES** | A service the screens rely on (`MobileAuthService`, `MobileApiClient`, `MobileLocalizationService`, `MobileMenu`, `ITokenStore`, `SecondStep`) or a generated test file the app does not have. A test file is the app's to extend: only its absence is reported. |
| **DIFFERENT FROM THE CURRENT TEMPLATE** | One of those services that is not what the tool generates today (not a failure without `--strict`). |
| **MISSING VALUES** | A line the current template marks as required, or a whole page that carries one — the second step's set-up on the login page, *Account security*, the clipboard registration (Tools 2.57.0). |
| **NO PROJECT RULES** | No `CLAUDE.md`. |

The same exit codes and the same `.asdamir/doctor-accepted.txt` apply. Measured on a mobile app generated by
Tools 2.25.0: six findings — the silenced SQLite advisory and five SQLitePCLRaw pins.

**Marking a value in a template** (for framework developers). Put `// asdamir:doctor require "<fragment>"` at the
end of the line that carries it; doctor then requires that fragment (whitespace-insensitive, comments ignored)
in the app's file at the same path. Mark a value in the same edit that changes it — a changed value with no
marker is invisible to doctor.

**What it cannot see.** Behaviour inside a file the app owns (a page, a controller of its own) beyond its marked values; a wiring call
made in another file than `Program.cs`; database content (use `localization verify` for seeds that were
never applied). It compares structure — a clean report means "nothing the generator would add is absent",
not "the app is correct".

| Option | |
|---|---|
| `-p`, `--path <dir>` | The app's root. Default: the current directory. |
| `--name <Name>` | The app's name, when it cannot be read from `src/<Name>.Gateway`. |
| `--mode commercial\|free` | Default: read from the app (a registration script under `db/admin-onboarding` means commercial). |
| `--strict` | Also fail when a framework-owned file merely differs. |

## `secrets`

Tooling for the at-rest encryption key (`Security:EncryptionKey`) and for JWT signing keys — generating a
pair (`new-signing-key`) and checking that every Gateway trusts a new one (`check-gateways`). Encryption
keys are read from environment variables by default (so they stay out of shell history); flags override
for interactive use.

**On an Oracle vault (Tools 2.47.0):** `rotate-key`, `encrypt-plaintext` and `upgrade-legacy` take
`--vault-provider oracle`. The connection string is then the whole target — give it with `--connection` or,
better, in `ASDAMIR_VAULT_CONNECTION` (`User Id=…;Password=…;Data Source=//host:1521/service`); `--server`,
`--database`, `--user` and `--password` describe a SQL Server and are refused (exit `64`). Everything else —
the keys, the dry-run, `--apply`, the single transaction, the exit codes, what is printed — is the same.

**On a free-mode app's own database (Tools 2.59.0):** the same three commands, on SQL Server and on Oracle. Such an app
has no AsdamirVault: its secret settings (`AppConfigurations`) and its people's authenticator keys (`UserSecondSteps`) are
in its own database, encrypted under its Gateway's `Security:EncryptionKey`. Give that database's connection string in
`ASDAMIR_VAULT_CONNECTION` (or `--connection`); the command says "This is a free-mode app's own database" and leaves out the
tables such an app does not have. (Before, `rotate-key` and `upgrade-legacy` ended with an "invalid object" error there.) A
database that is neither — no `Apps`, and no `AppConfigurations` with `Users` — is refused with exit `1` instead of "0 values".

### `secrets rotate-key`

- **A value in the legacy v1 form is carried to the new key** (and written as v2), and the console's own
  registration row — `(self-managed)`, which every vault has — is left alone. (Before Tools 2.31.0 that row
  stopped every rotation of a real vault: it was read as ciphertext no key could open.)
Re-encrypts every at-rest secret in AsdamirVault from an OLD key to a NEW key — `Apps.EncryptedClientSecret`,
`AppConfigurations` rows with `IsEncrypted=1`, a secret setting's push still queued for retry
(`FailedSyncOps`, since Tools 2.32.0) and people's authenticator keys (`UserSecondSteps`, Tools after 2.55.0; recovery
codes are digests and have to be made anew) — so you can rotate `Security:EncryptionKey` without losing data.
**Dry-run by default** (decrypt + re-encrypt + verify, no writes); `--apply` commits in a single
transaction. Idempotent (rows already on the new key are skipped). If any value opens under neither key it
refuses and rolls back, **naming every such row** (before Tools 2.32.0 it stopped at the first). Such a value
was written under some other key: replace it (an app's client secret: rotate it in the console; in a free-mode app a setting is
entered again on the Settings page and a person's second step is reset on the Users page), then run again. A setting is named by
its key and an authenticator key by its user's id, beside the row's id (Tools 2.59.0).

```bash
export ASDAMIR_OLD_ENCRYPTION_KEY='<current key>'
export ASDAMIR_NEW_ENCRYPTION_KEY='<new 32+ char key>'
asdamir secrets rotate-key --server <sql> --database AsdamirVault --user <login> --password <pwd>          # dry-run
asdamir secrets rotate-key --server <sql> --database AsdamirVault --user <login> --password <pwd> --apply  # commit
```

Connection flags match `db apply` (`--connection` / `--server`+`--database`+`--user`+`--password`; omit
`--user` for Windows integrated auth). Keys/salts: `--old-key`/`--new-key` (+ `--old-salt`/`--new-salt`)
or the `ASDAMIR_OLD_ENCRYPTION_KEY` / `ASDAMIR_NEW_ENCRYPTION_KEY` (+ `…_SALT`) env vars. A salt shorter than
16 characters is a usage error (exit `64`) in every `secrets` command since Tools 2.36.0 — the application refuses
it too since Core 2.12.0; before, both ignored it, so leave the salt empty to use the key such a deployment derived.

- **`--connection` decides the database.** With a full connection string the command works on the database
  that string names; `--database` overrides it only when you pass it. (Before Tools 2.2.0 it always used a
  database called `AsdamirVault` on that server, whatever the connection string said.) With `--server` alone
  the database defaults to `AsdamirVault`.
- **A row flagged encrypted that holds plaintext stops the rotation**, with a message naming the row —
  there is nothing to re-encrypt. Run `secrets encrypt-plaintext` under the old key first, then rotate.
- **Secret settings stored as plaintext are not part of a rotation**; the command prints how many there
  are. Encrypt them with `secrets encrypt-plaintext`.

### `secrets encrypt-plaintext`

Encrypts every **secret setting that is still stored as plaintext** in AsdamirVault and flags it encrypted:
`AppConfigurations` rows marked `IsSecret` or `IsEncrypted` whose value is not `v2:` ciphertext. These are
secrets saved before the console started encrypting on save, or written directly by a seed or a script.
**Dry-run by default** — it lists the setting names it would change; `--apply` commits in one transaction.
Values are never printed.

```bash
export ASDAMIR_ENCRYPTION_KEY='<the deployment's Security:EncryptionKey>'
asdamir secrets encrypt-plaintext --connection "<vault connection string>"           # dry-run: names only
asdamir secrets encrypt-plaintext --connection "<vault connection string>" --apply   # commit
```

| Exit | Meaning |
|---|---|
| `0` | every secret setting is ciphertext this key can read (after this run, or already) |
| `1` | at least one setting is encrypted under a **different** key, or is in the legacy v1 form. It is named and left untouched; the plaintext ones were still encrypted. Check the key, or re-enter that setting in the console; a legacy one is rewritten by `secrets upgrade-legacy`. (Before Tools 2.31.0 a legacy value was taken for plaintext and encrypted a second time — the reader then got the old ciphertext as its secret.) |
| `64` | missing key or connection |

Use the key the deployment runs with (`--key` or `ASDAMIR_ENCRYPTION_KEY`; `--salt` if you set
`Security:EncryptionSalt`). Restart AppManagement afterwards — it loads its settings at startup. Idempotent:
a second run changes nothing. A non-secret setting is never touched.


### `secrets encrypt`

### `secrets upgrade-legacy`

Finds the at-rest secrets still in the **legacy v1 form** — AES-CBC with no integrity check, written before the
`v2:` (AES-256-GCM) form existed — in `Apps.EncryptedClientSecret` and the secret `AppConfigurations` rows, and
with `--apply` rewrites them as `v2:` in one transaction. **Dry-run by default**: it names the rows (an app's
code, a setting's key), never a value.

```bash
export ASDAMIR_VAULT_CONNECTION='<vault connection string>'
export ASDAMIR_ENCRYPTION_KEY='<the deployment's Security:EncryptionKey>'
asdamir secrets upgrade-legacy            # dry-run: names only
asdamir secrets upgrade-legacy --apply    # rewrite as v2
```

| Exit | Meaning |
|---|---|
| `0` | no legacy value remains (none found, or all rewritten) |
| `1` | a dry-run found legacy values (listed) — or a rewritten value failed verification and nothing was committed |
| `64` | missing key or connection |

Why it exists: the legacy form carries no integrity check. Since Core 2.12.0 the framework refuses it unless
`Security:AllowLegacyCiphertext=true`; an installation that still holds such values sets that, runs this until
it exits `0`, and removes the setting. (This command reads the legacy form itself, so it needs no setting.) With `--kdf sha512` the `v2:` values still under the PBKDF2-SHA256 key count as legacy too, and are
rewritten under the PBKDF2-SHA512 key (Core 2.10.0+ must be what reads them). A value is taken for legacy only
when it decrypts under this key to valid text — plaintext, the
console's `(self-managed)` marker and ciphertext under another key are left to `encrypt-plaintext` and
`rotate-key`. Restart AppManagement after `--apply`.

Encrypts a value with `Security:EncryptionKey` and prints the `v2:` ciphertext — to seed an encrypted
`AppConfigurations` value or a `v2:` Companies connection string. (There is no `decrypt` — it never prints
a stored secret back.)

```bash
export ASDAMIR_ENCRYPTION_KEY='<key>'
asdamir secrets encrypt --value 'the-plaintext'     # or: echo 'the-plaintext' | asdamir secrets encrypt
```

**`--kdf sha256|sha512` (Tools 2.34.0) — on every `secrets` command that WRITES a value** (`encrypt`,
`encrypt-plaintext`, `rotate-key`, `upgrade-legacy`): which PBKDF2 key the value is encrypted under. Reading
accepts both. The default is `sha256` because the reader is a control plane that may run a Core older than
2.10.0, which cannot open a SHA-512 value; pass `sha512` once every reader runs Core 2.10.0 or later. On
`upgrade-legacy`, `--kdf sha512` also lists and rewrites the `v2:` values still under the SHA-256 key.

### `secrets new-signing-key`

Generates an EC P-256 key pair for `ES256` token signing. The **private** key is the issuer's
`Jwt:SigningKeyPem`; the **public** key is every validating host's `Jwt:PublicKeyPem`. See
[Authentication → Signing keys](fundamentals/authentication.md#signing-keys-symmetric-or-asymmetric).

```bash
asdamir secrets new-signing-key --out ./keys   # writes jwt-signing-key.pem (owner-only) + jwt-public-key.pem
asdamir secrets new-signing-key                # prints both PEMs instead
```

With `--out`, existing key files are not overwritten unless `--force` is passed (replacing a signing key
in use invalidates every token it signed). Exit codes: `0` written/printed · `1` generation or I/O failure ·
`64` usage, including "key files already exist".

### `secrets check-gateways`

**Read-only.** The gate between step 1 and step 2 of [moving off the shared `Jwt:Key`](secret-rotation.md#moving-from-the-shared-jwtkey-to-asymmetric-signing):
before AppManagement starts signing with a new `Jwt:SigningKeyPem`, it asks every managed app's Gateway
whether it already trusts that key. For each **active** row of `dbo.Apps` (the control plane's own row is
skipped) it signs one short-lived token with the new key and sends **one** GET to the app's Gateway. Nothing
is written — no database row, no configuration, no file.

```bash
asdamir secrets new-signing-key --out ./keys                       # step 1: the NEW pair
asdamir secrets check-gateways --key-file ./keys/jwt-signing-key.pem \
  --connection "Server=<sql>;Database=AsdamirVault;User ID=<login>;Password=<pwd>;TrustServerCertificate=true"
```

```text
Probing with the key in --key-file (kid H7Y7OZSAGxVo…) — iss 'asdamir-adminconsole-api', aud 'asdamir-adminconsole-clients', GET gateway/admin/audittrail?limit=1

APP          GATEWAY URL                 RESULT        DETAIL
Billing      https://billing.example/    ACCEPTED      403 after authentication (refused by authorization, as designed)
Orders       https://orders.example/     REFUSED       401: The signature key was not found
Reports      https://reports.example/    UNREACHABLE   connection failed: Connection refused (reports.example:443)
Shop         https://shop.example/       INCONCLUSIVE  401 for a reason other than the key: The issuer 'x' is invalid

1 of 4 Gateway(s) trust the new key. Do NOT switch AppManagement yet.
```

| Result | Means |
|---|---|
| `ACCEPTED` | The Gateway authenticated the token, then refused it by authorization (`403`) — **the key is trusted**. |
| `REFUSED` | `401` whose `WWW-Authenticate` names the signature ("The signature key was not found" / "The signature is invalid") — **the key is not trusted**. |
| `UNREACHABLE` | No HTTP answer: connection, DNS, TLS, or no answer within `--timeout`. |
| `INCONCLUSIVE` | An answer that says nothing about the key — the detail says which: a `401` for another stated reason (issuer, audience, lifetime) or for **no** stated reason (a generated Gateway's app-boundary check, e.g. a `dbo.Apps.Code` that differs from the Gateway's `App:Code`), a redirect, a `2xx`, a `404`, a `5xx`. |

**An app that does not serve the probe endpoint.** `gateway/admin/audittrail` is served by a free-mode app and
by a commercial app generated before Tools 2.4.0. A commercial app generated since then keeps its audit trail
centrally and serves no such endpoint — for it, this is the normal path. The probe then gets a `404`, which
alone says nothing about the key. The check
decides it with a **control request** (Tools 2.3.2+): the same GET, signed with a key generated on the spot
that no Gateway knows. If the Gateway refuses the control with a `401` naming the signature while the real
token got the `404`, authentication ran on that route and told the two keys apart — the row is `ACCEPTED`,
and the detail says so. If the control gets the same `404`, authentication did not judge either token and the
row stays `INCONCLUSIVE`. The control request is sent only after a `404`, is equally read-only, and carries a
token that is valid nowhere.

**What is sent, and why.** A user-shaped app token — `token_use=app`, `app_code` = the app's registered
code, `aud` = `--audience`, a `tid`, ES256 with the key's RFC 7638 `kid`, valid two minutes — to
`gateway/admin/audittrail?limit=1`. A Gateway that serves that endpoint guards it with the `AppMgmtClient` policy,
which requires a `client_id` the probe deliberately does not carry, so a trusted token is refused by
**authorization** (`403`) before the controller runs and an untrusted one by **authentication** (`401`). An
orchestration token is not used: a Gateway generated before 2.0, or a hand-written one, does not know the
orchestration audience and would answer `401` while in fact trusting the key.

**A Gateway that follows `Jwt:JwksUrl` reads `REFUSED` before step 2** — and that is true: it trusts only the
keys AppManagement publishes, and AppManagement publishes the new key only once it signs with it. That is
why step 1 pins the new **public** key on each Gateway (`Jwt:PublicKeyPem`, beside the shared key); see the
procedure. After step 2 the same command, run with AppManagement's key, re-checks every Gateway either way.

| Flag | Default | |
|---|---|---|
| `--key-file`, `-k` | — (required) | The NEW **private** key PEM (`jwt-signing-key.pem`). The key itself is never accepted on the command line, and is never printed — not in output, not in an error. A public key, an encrypted key or a non-P-256 key is a usage error. |
| `--connection`, `-c` (alias `--vault-connection`) / `--server`+`--database`+`--user`+`--password` | — | AsdamirVault. **Required** — a connection is never defaulted. |
| `--issuer` / `--audience` | `asdamir-adminconsole-api` / `asdamir-adminconsole-clients` | What the Gateways expect — AppManagement's `Jwt:Issuer` / `Jwt:Audience`. |
| `--app <Code>` | every active app | Probe only these apps (repeatable). An unknown code is a usage error. |
| `--timeout <s>` | `10` | Per Gateway, 1–120. |
| `--allow-untrusted-certs` | off | Development only: TLS server certificates are **not** validated; a warning line is printed. Without it TLS validation is on. |

Redirects are **not** followed (a followed redirect drops the `Authorization` header and would misreport the
Gateway): a `3xx` is `INCONCLUSIVE` naming the target — register the final URL.

Exit codes: `0` **only** when at least one Gateway was probed and **every** probed Gateway is `ACCEPTED` ·
`1` at least one is `REFUSED`, `UNREACHABLE` or `INCONCLUSIVE` — **or no active app was found** (nothing
checked is not a pass) · `64` usage: no or unusable `--key-file`, no connection, an unknown `--app`, a bad
`--timeout`, **or a vault that cannot be read** (nothing was examined — the same rule as
`audit verify-signatures` against an unreadable ledger) · see [Exit codes — NORMATIVE](#exit-codes-normative-and-the-same-model-for-every-command).

Full procedures (incl. `Jwt:Key` and per-app client-secret rotation): **[Secret Management & Key Rotation](secret-rotation.md)**.

## See also

- [Getting Started](getting-started.md) · [Modules](fundamentals/modules.md) · [Data Access](fundamentals/data-access.md)
