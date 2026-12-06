---
name: asdamir-config-setting
description: Use when adding a runtime/UI tunable (timeout, toggle, limit, etc.) to AppManagement or a generated app. Settings are DB-backed in AppConfigurations (AsdamirVault, AppId-scoped) — never hardcoded in code/markup. Trigger on "add a setting/option/flag", "make X configurable", "where do I put this value", "feature toggle".
---

# Asdamir: add a DB-backed setting

Runtime/UI settings are DB-backed in **`AppConfigurations`** (`[Key]`/`[Value]`/`[IsActive]`/`[Category]`/…),
never literals in code/markup. Per the **CENTRAL model**, `AppConfigurations` lives **once in AsdamirVault,
scoped by `AppId`** — a generated app does **NOT** keep its own `AppConfigurations` table. Deep reference:
`CLAUDE.md` → CENTRAL RULE + "Per-app `AppConfigurations`", `docs/fundamentals/configuration.md`.

## Where config lives + how it's read (two cases)
- **AppManagement (the control plane)** owns AsdamirVault as its OWN database, so its API registers the table
  into `IConfiguration` at startup via Core's DB-backed source —
  `builder.Configuration.AddDatabaseConfiguration(factory, o => o.AppId = SelfApp.Id)` (`Asdamir.Data.Configuration`).
  It is **SCOPED**: it loads the `IsActive=1` rows of the **SelfApp** scope plus the global `AppId IS NULL` rows
  (own row wins on a key clash) and never another app's rows; refreshes on an interval. Reachable as
  `builder.Configuration["Key"]`, `GetSection(...)`, and strongly-typed `Configure<TOptions>(GetSection(...))`.
  Loader facts (`DatabaseConfigurationOptions`): keys are case-insensitive; the first load is synchronous; a
  failed reload keeps the last-known-good values; `ProtectedKeys` (default `Jwt:Key`, `Security:EncryptionKey`,
  `ConnectionStrings:*`, `Persistence:UseInMemory`) can **never** be supplied by a DB row — they are dropped and
  logged; `app.Configuration.AttachDatabaseConfigurationLogging(loggerFactory)` after `Build()` gives the
  provider its logger.
- **Console config rows live at `AppId = SelfApp`, not `NULL`** (`AsdamirVault_145` moved the NULL-scoped rows
  and dropped the SelfApp→NULL rewrite from the `AppConfiguration_*` procs). `NULL` now means *global*, as it
  does for localization — seed a console tunable at SelfApp.
- **Secrets on the App Config API:** a row flagged `IsSecret` is returned with an **empty** `Value`; an upsert
  with `IsSecret=true` and an empty value **keeps the stored value** (so re-saving the masked row does not wipe
  it). **A secret is stored encrypted:** the console API encrypts the value on save (`v2:` AES-256-GCM under
  `Security:EncryptionKey`) and the row is flagged `IsEncrypted`; the DB configuration provider decrypts flagged
  rows on load **when the host sets `DatabaseConfigurationOptions.Encryption`** (AppManagement does). A value
  that does not decrypt is dropped and logged — never bound as ciphertext. Seed a secret key **empty** with
  `IsEncrypted=1`; never put a real secret in a migration.
- **A generated app** does **NOT** read `AppConfigurations` from its own DB (it has none) and does **NOT** call
  `AddDatabaseConfiguration` against its own DB. Its settings live in AsdamirVault **AppId-scoped** and are
  reached **through AppManagement's API** — exactly like menus/localization (the Gateway proxies
  `gateway/client-settings` → AppManagement, which resolves the app's `AppId` and returns only that app's slice
  via `IOptionsSnapshot<T>`, re-bound per request so a DB edit applies without redeploy). The UI/client tier
  never touches the DB (Layered rule). (This mirrors how mobile localization comes from the Gateway, not a
  local store.)
- **A setting the generated app's OWN Gateway must apply** (a request limit, a business tunable of the app):
  since Tools 2.11.0 the commercial Gateway receives its rows from AppManagement before it serves and every
  five minutes (`AddCentralAppSettings`, Asdamir.Data 2.6.0). Seed the row in `register_<app>.sql`, add the
  key's prefix to `AllowedPrefixes` in the Gateway's `Program.cs`, and read it where it is used
  (`IConfiguration` per request / `IOptionsMonitor<T>`) — a value copied into a variable while the app is
  being built is the local one. Secrets are not delivered this way; trust-deciding keys are refused.

- **A setting the UI host's framework reads while it is being built is NOT a central row.** Blazor's
  connection settings (`Blazor:ClientTimeoutSeconds`, `KeepAliveIntervalSeconds`, `HandshakeTimeoutSeconds`,
  `JSInteropTimeoutSeconds`, `DisconnectedCircuitRetentionMinutes`) are built into the circuit/hub options
  before the host listens, so a delivered value can never apply. They live in the Server's own appsettings /
  environment and are applied by `.AddAsdamirConnectionSettings(builder.Configuration)` (Asdamir.Web 2.11.0),
  which stops the host at startup on a value that cannot work. Before seeding any new row, ask WHEN its
  reader runs.

## To add a tunable
1. **Seed the key** into `AppConfigurations` **in AsdamirVault**, AppId-scoped:
   - AppManagement: an AsdamirVault seed migration (`asdamir-migration`).
   - a generated app: its `db/admin-onboarding/register_<app>.sql` (tagged with the app's `AppId`) — **NOT**
     the app's own `DbSeed.sql` (the app's DB carries business data only).
   Give it a sensible default + `Category` + its **type code** (`0` text, `1` number, `2` true/false,
   `3` JSON — the console edits and checks a saved value by it; `register_<app>.sql`'s `@Cfg` rows carry it
   as their fourth column). Example keys: `Session:IdleSeconds`, `Session:CountdownSeconds`,
   `Jwt:AccessTokenLifetimeMinutes`.
   **Describe it with a console text, not the row:** seed `Cfg.Desc.<Key>` (console scope, tr-TR/en-US/ru-RU,
   category `UI`) and leave the row's `Description` empty — the settings screen shows the text in the
   operator's language and keeps the row's description for an operator's own note (`AsdamirVault_200`).
2. **Bind it** with a strongly-typed options class on the tier that reads it —
   `Configure<MyOptions>(...GetSection(MyOptions.Section))` (e.g. `Asdamir.Core.Configuration.SessionTimeoutOptions`).
3. **For the UI**, consume it via the client-settings endpoint (AppManagement `GET /api/admin/client-settings`;
   a generated app's `GET /gateway/client-settings`, which proxies to AppManagement) — never read the DB from the UI.
4. Read via `IOptions<T>` / `IOptionsSnapshot<T>` — not `builder.Configuration["…"]` scattered around.

## DON'T
- **Don't bake the value** into a component, `Program.cs`, or `appsettings.json` — it goes in `AppConfigurations`
  (AsdamirVault, AppId-scoped) + an options class.
- **Don't give a generated app its own `AppConfigurations` table**, and **don't call `AddDatabaseConfiguration`
  against the app's own DB** — config is central (AsdamirVault, AppId-scoped), reached via AppManagement's API.
  `AddDatabaseConfiguration` is for **AppManagement** reading its OWN AsdamirVault DB.
- **Don't seed the key into the app's `DbSeed.sql`** — seed it into AsdamirVault via `register_<app>.sql`.
- **Don't read `AppConfigurations` from the UI tier** — surface it via the client-settings API endpoint.
- **Don't put a protected key in `AppConfigurations`** (`Jwt:Key`, `Security:EncryptionKey`, `ConnectionStrings:*`,
  `Persistence:UseInMemory`) — the loader drops it; those come from user-secrets / environment only.
- **Don't call `AddDatabaseConfiguration` unscoped on a table shared between apps** — set `AppId`.

## Free mode (no control plane)
A free-mode app owns its `dbo.AppConfigurations` (no `AppId`). Since Tools 2.8.4 its Gateway reads the table
with `AddDatabaseConfiguration` (first load before anything binds, then every five minutes), with `Encryption`
set: store a secret as `asdamir secrets encrypt` output with `IsEncrypted = 1` and the consumer gets the secret.
A row can never supply `Jwt:Key`, `Security:EncryptionKey` or `ConnectionStrings:*`. Seed a new key in the
free-mode seed template, not in `register_<app>.sql`. Do not go back to a hand-written `SELECT` in `Program.cs`.
The free-mode `@Cfg` rows carry the same type code as the commercial ones (4th column, Tools 2.12.5). A setting
that has a commercial twin is read with the SAME range and fallback in both modes (the free-mode sign-in
controller's `Setting(key, fallback, min, max)` mirrors `AppSignInRules`): read a number with `int.TryParse`, never
`GetValue<int?>` — that throws on a value that is not a number and fails the request.

**`IsActive = 0` means "does not apply", in every reader, in both modes.** The framework's configuration source
reads active rows only, AppManagement applies the same rule to a managed app's rows, and the free-mode
`AppConfiguration_GetAll` filters too (Tools 2.12.6). A new reader of an app's rows asks for the active ones. AppManagement's settings screen switches a row off and on; saving a value never changes the flag.
