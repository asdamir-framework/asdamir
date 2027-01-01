---
name: asdamir-new-app
description: Use when scaffolding a brand-new application (or mobile app) on the framework — generating the Server + Gateway tiers, wiring secrets, creating its DB, and registering it in AppManagement. Trigger on "new app", "scaffold an app", "create a managed app", "new mobile app", "onboard an app".
---

# Asdamir: scaffold a new app end-to-end

`asdamir new app <Name>` emits a self-contained skeleton: **`<Name>.Server`** (Blazor Web App, the UI
tier) + **`<Name>.Gateway`** (REST API tier) + the app's own DB schema/seed + a
`db/admin-onboarding/register_<name>.sql` (the managed-app registration/integration contract is part of the
commercial AppManagement). Deep reference: `docs/cli.md`, `docs/mobile.md`, and `CLAUDE.md` → CENTRAL +
Layered rules.

> **Project names are DEFAULTS and are overridable at generation.** `<Name>.Server` / `<Name>.Gateway`
> are just the prompted defaults (`AppCommand` asks "UI (Server) proje adı" / "REST API (Gateway) proje
> adı"). A real generated app may carry custom names — e.g. the reference `GeneratedApp` was generated as
> **`GeneratedApp`** (UI) + **`GeneratedApi`** (API) under `src/`. So match the *roles* (UI tier vs
> REST/API-Gateway tier), not the literal `.Server`/`.Gateway` suffixes, when reading an existing app.

## The model (read first)
- **Business data** → the app's **own** DB (starts with `DemoItems`; grow via the `asdamir-new-entity` skill).
- **Identity / menus / RBAC / config / localization / logs** → **central** in AsdamirVault, scoped by the
  app's `AppId`. The app reaches them **only through AppManagement's API**, via its Gateway proxy
  (`gateway/auth/login` → `app-login`, `gateway/menu` → `app-menu`, `gateway/localization` →
  `app-localization`, `gateway/client-settings`).
- **Ended sessions (commercial, Tools 2.10.0+):** the Gateway reads AppManagement's recent session cutoffs in the
  background (`AddCentralSessionCutoffs`, `Sessions:CutoffPollSeconds`, default 30) and refuses a token issued
  before its user's cutoff; the Server ends the session when a call is refused (`GatewayRefusalHandler`). Do
  not remove either half — without them a user an operator signed out keeps working until the token expires.
- **The app's own settings (commercial, Tools 2.11.0+):** the Gateway asks AppManagement for its rows before it
  serves and every five minutes (`builder.Configuration.AddCentralAppSettings()` + `builder.Services.AddCentralAppSettings(...)`)
  and applies the keys under `AllowedPrefixes` (`RateLimiting:` generated; add `"<App>:"` for your own). Read
  such a value where it is used, never into a variable while the app is built. AppManagement down at startup
  → local values, logged once, retried.
- **Layered:** the Gateway (API) owns all DB access; the Server (UI) only calls HTTP — no DB creds in the UI.

## Steps
`new app` asks for the SQL user + a **masked** password, then makes the app run-ready end-to-end:
auto-configures the Gateway dev user-secrets (CSPRNG `Jwt:Key` in free mode / the app's own service key `App:ServiceKeyPem` in commercial mode + `Security:EncryptionKey` +
`ConnectionStrings:Default` — in **user-secrets, NEVER appsettings.json**) **AND creates the DB + applies every
migration** (reusing the idempotent `db apply --create-database` runner). So a **free** app is generate → run:
```bash
asdamir new app MyPortal --mode free       # asks SQL user + password → secrets + DB created + migrations applied
cd MyPortal && ./restart-myportal.sh       # both tiers → sign in with the starter admin printed above
```
Notes:
- **`--no-db`** → files only, don't touch SQL (offline/CI); `new app` prints the `db apply` line. **Empty
  password** → same (no connection → DB skipped). **DB setup failure** → files still generated + the exact
  `cd <app> && asdamir db apply …` recovery command is printed. **`--no-secrets`** → skip user-secrets auto-config.
- **`db apply` stays** — it's what you run over the app's lifetime (after `new entity`, on clone, in CI/prod);
  `new app` just runs it once at creation.
- **Commercial mode** has **no `Jwt:Key`**: the Gateway validates against the keys AppManagement publishes
  (`<AdminConsole:BaseUrl>/.well-known/jwks.json`), so AppManagement must sign with `Jwt:SigningKeyPem`
  (if it still signs with a shared key, every call after login is a 401). The app's service key pair is
  generated for you: private half → Gateway user-secrets, public half → `register_<app>.sql`. You also run `db/admin-onboarding/register_<app>.sql` against **AsdamirVault**
  (registers the app + seeds its users/roles/permissions/menus/config/localization, AppId-scoped, and marks the
  app **central** — `Apps.ReceivesSyncPush = 0` — so AppManagement never pushes edits to it or queues retries;
  against a vault older than `AsdamirVault_154` that one step is skipped with a note: re-run after migrating).
- Optional: `dotnet build/test MyPortal.sln`; add features **from the app root** (`cd MyPortal`, then
  `asdamir new feature <Name> --fields "…"` — entity + page + menu, migration applied automatically; or
  `asdamir-new-entity` for the API-only slice). Undo the whole app with `asdamir rollback app MyPortal` (see Teardown).

## The app's own database on Oracle (`--db oracle`, Tools 2.43.0)
- Commercial mode only. The app's schema and every `new entity` migration are PL/SQL; the Gateway uses
  `Asdamir.Data.Oracle`; the generated C# is unchanged. The schema (a user) must exist; pass
  `--connection-string` to have the migrations applied, or run
  `asdamir db apply --provider oracle --migrations db/migrations`.
- `--vault-provider` then defaults to `oracle`.
- `add field` and `rollback <Name> --connection "<Oracle connection>"` work there (Tools 2.44.0). A required
  text column cannot be added (an empty text is NULL on Oracle — use `Name:string?`); the rollback's database
  steps are not one transaction, and each is safe to repeat.
- `--mode free --db oracle` works (Tools 2.45.0): the management schema, procedures, single sign-on and seed
  are written in their Oracle forms into the app's one schema; apply with
  `asdamir db apply --provider oracle --migrations db/migrations`. The seed's rows are derived from the SQL
  Server seed — add a text, permission or setting there and an Oracle app gets it.
- `--billing` works with `--mode free --db oracle` too (Tools 2.46.0). `rollback app` leaves the Oracle schema
  (a DBA's user) and says so.

## AppManagement's vault on Oracle (`--vault-provider oracle`, Tools 2.40.0)
- Commercial mode only. `register_<app>.sql` is then written as PL/SQL for an AsdamirVault on Oracle; apply it
  with `asdamir db apply --provider oracle --migrations db/admin-onboarding` (connection in
  `ConnectionStrings__Default`). The app's own database is SQL Server either way.
- The billing seed and the seeds of `new page` / `new feature` follow (Tools 2.41.0): the product is recorded
  in `.asdamir/template.json` (`"vaultProvider"`). The same `db apply` applies whatever is new in the folder.
- Refused: together with `--mode free`.
- `rollback`, `rollback app` and `localization verify` work on an Oracle vault too (Tools 2.42.0); they read the
  product from the app, or from `--vault-provider` when there is no app folder.

## The second sign-in step (both modes, always generated)
- Authenticator app + recovery codes + a sent code; *Account security* (`/my-security`) in the profile menu. Seeded so that
  nobody's sign-in changes: `TwoFactor:Required=none`; an administrator without one is taken to the page, not refused.
- **Commercial:** apply `db/admin-onboarding/seed_second_step.sql` to the vault after `register_<app>.sql` (the same
  `db apply` does it). **Free:** the `…__freemode_second_step.sql` migration; keep the recovery codes — no page resets another
  person's second step (in the database: `EXEC dbo.UserSecondStep_Remove @userId = …`).

## Who manages the app's users and roles (decided by the mode)
- **Commercial: only AppManagement, by the super admin.** The app has no Users or Roles page, no `users.manage` /
  `roles.manage` permission and no endpoint for them; its `Admin` holds every permission of the app's own work. Do not add
  such a page, and do not create an app's users by SQL. An app of Tools 2.55.0–2.57.0 still has them: `asdamir app doctor`
  lists the files, `asdamir app remove-administration` writes the vault script (`docs/cli.md`).
- Apply `db/admin-onboarding/seed_app_address.sql` to AsdamirVault **after** `register_<app>.sql` (a new app:
  `asdamir db apply --migrations db/admin-onboarding` runs the folder in order). It seeds the app's `App:PublicUrl` —
  set that to the app's real address: the reset mail links to `<App:PublicUrl>/reset-password`, and with no
  usable address no mail is sent. The pages' and the shell's texts are in `seed_app_texts.sql` beside it.
- **An app that is registered already: one file at a time** — `asdamir db apply --migrations db/admin-onboarding --file
  seed_app_texts.sql`. Without `--file` the folder's registration script may run again with its placeholder secret.
- **Free: no page, no endpoint (Tools 2.62.0).** Users, roles and grants are rows of the app's own database
  (`Users`, `Roles`, `RolePermissions`, `UserRoles`), written by a migration under `db/migrations` or by SQL, like
  the starter admin in `…__freemode_management_seed.sql`. A user needs an active role to sign in; a user inserted
  with `ForcePasswordChange = 1` must choose their own password first. No mail, no reset page.

## A free-mode app has no management pages (Tools 2.62.0)
- No Users, Roles, Menus, Settings, Texts, Error-log or Audit Trail page, and no Gateway endpoint for them. Do not
  add one by hand and do not look for `Auth/AppAdministration.cs` — the Gateway has `Auth/EndedSessions.cs`.
- A menu entry is a row of `dbo.Menus`, a setting a row of `dbo.AppConfigurations`, a text a call of
  `dbo.LocalizationResource_UpsertValue` (three cultures) — each in an idempotent migration. `new feature` /
  `new page` write theirs. The names Setting, Text, User, Role, Menu and Error are refused as a feature name.
- The audit trail is written to the app's own `dbo.AuditLog` and read in the database (`EXEC dbo.AuditLog_List`).
  Errors are on the console and in each tier's `logs/` folder; there is no `ErrorLog:ServerKey` secret.
- Screens are needed? Generate the app without `--mode free` and manage it from AppManagement.
- An app generated by Tools 2.61.0 or earlier keeps the pages it has; the tool no longer updates them.
  Details: `docs/cli.md` → "A free-mode app has no management pages (Tools 2.62.0)".

## Billing (opt-in `--billing`)
- **Off by default.** `asdamir new app MyPortal --billing` adds an **end-user payment page** (`/billing`):
  plans + current subscription + checkout that **redirects to the tenant's Paddle hosted page** (pass-through
  Merchant-of-Record). Without `--billing` no billing file is emitted (byte-identical scaffold).
- **Commercial (Model A)** — billing data + the Paddle secret live centrally in AsdamirVault (AppId-scoped);
  the app reaches them through AppManagement (`gateway/billing/*` → `api/admin/billing/*`, `AppId` resolved
  from the token's `app_code` claim). Apply `db/admin-onboarding/seed_billing.sql` against AsdamirVault
  **after** `register_<app>.sql` — it seeds the `billing.view` permission + `/billing` menu + `Billing.Page.*`
  localization (tr/en/ru) + the `Payment:Paddle:*` config templates (secrets empty — set the app's own keys).
- **Free (`--mode free`, Model B)** — self-contained: the Gateway serves billing **locally** from the app's
  OWN DB via the open-core `Asdamir.Payments` package (`LocalDbBillingStore` + Paddle/crypto rails + local
  webhook). No control plane, no central secret — the app owns its `Payment:Paddle:*` config. The app-DB
  billing tables are applied by its own `asdamir db apply` (`V*__freemode_billing_*.sql`).

## Mobile (`asdamir new mobile <Name>`)
MAUI Blazor Hybrid app (login, nav drawer, dashboard, 401 refresh, offline cache). Needs
`dotnet workload install maui-android` + an Android SDK platform; build a **single RID**
(`dotnet build … -f net10.0-android -r android-arm64` — a plain multi-RID build fails NETSDK1047). See
`docs/mobile.md`.

## Teardown — `asdamir rollback app <Name>` (the inverse of `new app`)
Undo a whole generated app: it removes the **directory** (the dir whose `<Name>.sln` exists), `DROP DATABASE`s
the app's **own DB** (free **and** commercial), and — commercial + `--vault-connection` — purges the
**AsdamirVault registration** + AppId-scoped rows via `dbo.App_Purge`. DESTRUCTIVE + interactive (shows the full
path + server/db + vault code, asks `[y/N]`; `-y` for scripts). Fail-closed: never drops `AsdamirVault`/system
DBs, and `App_Purge` refuses the self-app; every step is idempotent (missing = "already gone"). Prefer this over
a hand `DROP DATABASE` + `rm -rf`.
```bash
asdamir rollback app MyPortal -o <parent-dir> -S localhost -U sa -P <pwd> --vault-connection "<AsdamirVault>"
```

## DON'T
- **Don't put management tables/seed in the app's own DB** — central seed goes via `register_<app>.sql`
  into AsdamirVault.
- **Don't put a connection string in `appsettings.json`** or in the Server (UI) tier — Gateway-only, via
  user-secrets/env.
- **Don't give a commercial Gateway a `Jwt:Key`** — it holds no token-signing key; issuer/audience must
  match AppManagement's. **Don't regenerate the app and re-run an old `register_<app>.sql`**: the service
  key in that file pairs with the user-secrets written in the same `new app` run.
- **Running `register_<app>.sql` / `seed_billing.sql` again is safe for settings from Tools 2.12.4**: they add
  only the settings the app lacks. A script generated earlier writes every setting back to its default (and
  the billing seed blanks the Paddle keys) — don't re-run one of those on a live app.
- **Don't point a test host at a real control plane, or bind its HTTP clients by name.** The generated
  `SmokeFactory` uses `https://appmanagement.invalid/` and binds EVERY named client to the stand-in
  (`ConfigureAll<HttpClientFactoryOptions>`); a client added to the Gateway is covered without an edit.
  `AppManagementIsolationTests` goes red otherwise. Keep `preserveStaticLogger: true` on `UseSerilog`, or test
  hosts in one process write into each other's logs.

## An app generated by an earlier tool

`asdamir new app` only helps apps generated from now on. For an existing app run, from its root:

```bash
asdamir app doctor
```

It is read-only and lists what the app is missing compared with the current templates (framework-owned files,
wiring calls in `Program.cs`, routes the UI calls and the API does not serve, browser helpers, package pins).
Fix what is missing by copying from a scratch app generated with the current tool; record a deliberate
difference in `.asdamir/doctor-accepted.txt` with its reason. See `docs/cli.md` → `app doctor`.

## What the app starts with besides code (Tools 2.16.0)
`new app` also writes **`CLAUDE.md`** (the project rules: Asdamir components before hand-written markup, CSS
isolation, localized text, idempotent migrations, secrets, a session note per work session) and
**`.claude/memory/README.md`** (the note format). Both are committed and the file is the app's own afterwards —
add the product's domain rules in its last section. Do not delete them when cleaning up a fresh app. An app
generated earlier: `asdamir app doctor` reports the missing file ("NO PROJECT RULES").

## Audited endpoints name their target (Tools 2.17.0)
The generated audit trail reads an entry's target from the route's `id`, `code` or `key`. A write endpoint whose
route names it differently (`periods/{periodId}/close`, `runs/{runId}/items/{itemId}`) is recorded with an
empty target unless it says which value it acts on:
`[AuditAction("reporting.period-close", "ReportingPeriod", TargetRoute = "periodId")]`. The same target is
recorded when the request is refused (401 / 403). When adding a controller by hand, give every write action its
own action name and, where the route needs it, its `TargetRoute`.

## Audit names and invalid bodies (Tools 2.18.0)
An endpoint without `[AuditAction]` is named `<controller>.<action method>` (`reporting.close-period`) in a new
app — `Audit:DefaultActionName` is `Method` in the Gateway's `appsettings.json`. An app generated earlier has
no such setting and keeps `<controller>.<verb>`; do not set `Method` there without the owner's decision (it
splits an action's history across two names). `AuditTrailTests` fails when two audited write endpoints share
a name. A write `[ApiController]` rejects for an invalid body (`400`) is recorded as a failure that names the
refused fields, never a submitted value.
