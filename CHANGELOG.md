# Changelog — Asdamir

All notable changes to this repo. Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).
Versioning: [SemVer](https://semver.org/spec/v2.0.0.html).

The open-core packages (`Asdamir.Core`, `Asdamir.Data`, `Asdamir.Web`) share one version via
`Directory.Build.props`; `Asdamir.Payments` is cohort-aligned; the CLI (`Asdamir.Tools`) versions
independently.

**Currently published on nuget.org** — the table below is GENERATED from the manifest that also drives the
generated-app pins, so it cannot drift from what the feed actually serves. It replaces a hand-written
sentence that was, when this was written, three releases stale.

<!-- published-versions:begin — GENERATED from src/Asdamir.Tools/published-versions.json by
     packaging/sync-published-versions.sh. Do NOT hand-edit: edit the manifest and re-run. -->
| Package | Published on nuget.org | Next (in this repo) |
| --- | --- | --- |
| `Asdamir.Core` | `2.18.0` | — |
| `Asdamir.Data` | `2.12.1` | — |
| `Asdamir.Data.Oracle` | `1.0.2` | — |
| `Asdamir.Payments` | `1.3.3` | — |
| `Asdamir.Tools` | `2.61.0` | `2.62.0` built, pending publish |
| `Asdamir.Web` | `3.0.0` | — |

*A "Next" ahead of the published column is the normal pre-publish state — the version is built here but
not pushed yet. The published column is what a fresh `asdamir new app` pins.*
<!-- published-versions:end -->

## [Tools 2.62.0 · AppManagement 2.0.1] — 2027-01-01 — a free-mode app has no management pages

- **`asdamir new app --mode free` no longer generates management pages.** Gone from a new free-mode app: the pages
  Users, Roles, Menus, Settings, Texts, Errors and Audit Trail; the Gateway endpoints behind them (`gateway/users`,
  `gateway/roles`, `gateway/menus`, `gateway/settings`, `gateway/texts`, `gateway/errors`, `gateway/audittrail`); their
  procedures, permissions (`users.manage`, `roles.manage`, `menus.manage`, `settings.manage`, `texts.manage`,
  `errors.view`, `errors.manage`, `audit.view`), menu entries and texts; the app's error-log table and the
  `ErrorLog:ServerKey` secret; and the separation-of-duties and authority rules that guarded those pages. Those screens are
  AppManagement's: an app that needs them is generated in the default mode and managed from there.
- **What a free-mode app keeps:** its own tables for users, roles, permissions, menus, settings and texts; sign-in, the
  second step and the Account security page, single sign-on, access by an active role, sessions that stay ended, the change
  of a password somebody else set, billing (`--billing`), and the writing of its audit trail to `dbo.AuditLog` (read it in
  the database; `AuditLog_List` is still there). Errors go to the console and to log files. A user, role, menu, setting or
  text is added by a migration of your own.
- The migrations of a new free-mode app are ten (were fifteen); `Roles.IsActive` and the two readers that honour it are
  in the base schema and procedures. `Auth/EndedSessions.cs` replaces `Auth/AppAdministration.cs`.
- A commercial app is generated exactly as before.
- In a free-mode app "administrator" (for `TwoFactor:AdminFloor`, and for the password way back in when sign-in is by single
  sign-on only) is whoever holds `admin.access`, which the Admin role has. The code compared a permission list with the
  role's name, so on a real database the single-sign-on way back in opened for nobody.
- A free-mode app generated before Tools 2.55.0 gets `Roles.IsActive` from the access-by-role migration.
- AppManagement 2.0.1: the in-app Help says the same as the pages above. No code or database change.
- *Existing free-mode app:* nothing to do. It keeps the pages it has; the tool no longer updates them, and
  `asdamir app doctor` neither reports them nor asks for `Auth/EndedSessions.cs`. `new feature Setting` (and `Text`, `User`,
  `Role`, `Menu`, `Error`) stays refused in every free-mode app, because such an app may hold a page with that permission.

## [Web 3.0.0 · Tools 2.61.0] — 2026-12-31 — Microsoft FluentUI 5

- **Asdamir.Web is built on FluentUI Blazor 5.2** (it was 4.14). Microsoft announced support for version 4 only until at least
  November 2026. No Asdamir component changed its name or parameters, so pages stay as they are.
- `AsdamirThemeProvider` sets FluentUI's colours through its theme service; toasts and the information dialog use the new services.
  A toast on a page without `<AsdamirAppProviders />` is logged and does not end the page. The dialog's button is worded in the
  user's language. `AsdamirSpinner` is drawn by its own CSS and gained `Class`.
- `asdamir app doctor` reports an app whose `App.razor` lacks the two lines below (Tools).
- **Removed from the package:** `css/components.css`, `css/datagrid-global.css`, `css/enterprise-framework.css`,
  `css/themes/custom-colors.css`, `js/datagrid.js`, `js/datagrid-shadow-fix.js`, `js/fluent-select-fix.js` — repairs for FluentUI 4
  that nothing loaded.
- *Existing app — by hand:*
  1. `Directory.Packages.props`: `Asdamir.Web` 3.0.0, `Microsoft.FluentUI.AspNetCore.Components` and `…Components.Icons` 5.2.0.
  2. `App.razor`: the FluentUI stylesheet link before `asdamir-theme.css`, and `<body no-fuib-style>`
     (`docs/ui-components.md`, "FluentUI v5"). **Without the second a long page cannot be scrolled.**
  3. A `<Fluent…>` tag of your own follows Microsoft's migration guide. A test that substitutes `IToastService` or `IDialogService`
     drops that line: `AddFluentUIComponents()` registers the real ones.

## [Web 2.26.0 · Tools 2.60.0] — 2026-12-31 — the themes have values of their own

- **Every colour of the shared theme is chosen for Asdamir** (Web): page, surfaces, borders, text, sidebar, the accents of the
  themes and dark mode. The names people read are new: Iris, Indigo, Ocean, Violet, Cobalt, Mint, Navy, Terra, Night. The stored
  keys (`pixel`, `modern`, `material`, `saas`, `galaxy`, `luxe`, `neon`, `retro`, `dark`) are unchanged, so nobody's choice is lost.
- **Easier to read:** white text on a button is at least 4.5:1 on every light theme (it was 3.4:1 on the default one); in dark mode
  each theme has a lighter accent for links and labels. Mint and Terra have row stripes in their own tone.
- `AsdamirThemeProvider`'s accents and its default (`#6b58cc`) follow. The Inter font's licence (`fonts/OFL.txt`) is in the package.
- *Existing app:* the colours come with Web 2.26.0. Its theme menu keeps the old names and dots until you copy the `_themes` list
  from a new app's `ThemeSelector.razor`. An app that sets `--asd-accent` in its own `app.css` keeps that colour.

**What the recent releases contain** — history, not a statement of the current version: (Web `2.1.0`: the FluentUI-**isolation facades, batch 2** — 11 more components (`AsdamirSelect`/`Stack`/`TextArea`/`Switch`/`Checkbox`/`DatePicker`/`RadioGroup`+`Radio`/`MessageBar`/`Label`/`Spacer`/`Anchor`) so caller-side raw `<Fluent*>` component usage is now 0. Web `2.0.2`: additive `Required`+`Class` on the input components. Web `2.0.0`: the FluentUI-**isolation facades** — callers no longer reference `Microsoft.FluentUI.*`; **BREAKING**, the notification service was renamed — see the entries below. Web `1.6.0` added the `AsdamirTextInput` + `AsdamirNumberInput<T>` input components. Earlier: central error visibility for generated apps — the `AppLogForwardSink`. Earlier: the shared INSPINIA theme as a static web asset + chrome components in Web `1.4.0`–`1.5.3`, the `audit permissions` / AUD016 gate — see the Tools 1.4.1 entry below; the `IBackgroundJobHandler` run-context — see the 1.5.0 entry below; the Gateway background-run primitive + the localization-completeness gate landed in 1.4.0). Earlier: **Tools `1.3.15`** (generated SQL bracket-quotes every table/column identifier so reserved-word field names stay valid, and the generated `run-tests.sh` keeps a Docker-free default run; generated apps enforce a nonce-based CSP + ship an audit trail; `new entity`/`new page`/`new feature`/`add field` run from the app root + auto-apply the generated migration, with `--no-db` to skip, and print a restart reminder after applying; generated apps bind the auth cookie to a server-side session registry so a restart / re-create ends the session; `rollback app` reads the DB connection from the Gateway user-secret + hides the vault line when the mode is undetermined; generated `restart-<app>.sh` frees the port; `new app` is generate → run: writes the
Gateway dev user-secrets + creates the DB + applies migrations; a profile menu + self-service change-password page in BOTH modes, and the forced first-login change-password flow removed). Data `1.2.1`'s FeatureManager value-type fallback fix shipped **inside Data `1.3.0`** (never published separately).

AppManagement (the commercial control plane) is not packed to NuGet — it ships as a compiled release for
commercial customers.

## [Unreleased · AsdamirVault_310]

- **Documentation and in-app Help:** the AdminConsole page lists every page of the console and what it is for; the customer/order
  demo is rewritten for today's CLI (`new feature`; every command was run); Background Jobs no longer names two methods that do
  not exist; the Help's front page no longer lists documents it does not carry.

- **The page "My security" is called "Account security"** (tr "Hesap güvenliği", ru "Безопасность аккаунта"), in the console, in every
  normal app (from the control plane, no change in the app) and in apps generated by the next Tools. The address stays
  `/my-security`. *Existing free app:* its administrator changes `Menu.MySecurity` and `Security.Title` on the app's own Texts page.

## [Tools 2.59.1] — 2026-12-27 — new apps take Web 2.25.0

- `asdamir new app` writes `Asdamir.Web` 2.25.0. Tools 2.59.0 was published with 2.24.0 inside: an app generated by it builds and runs,
  with the previous PDF library. **For such an app:** set `Asdamir.Web` to `2.25.0` in `Directory.Packages.props`. Nothing else differs.

## [Web 2.25.0 · Tools 2.59.0 · AsdamirVault_307–309] — 2026-12-27 — the open debts

- **Web 2.25.0 — the PDF export needs no licence.** It draws with SkiaSharp (MIT) instead of QuestPDF, whose free licence ends
  at a company size. The Inter font is embedded, so Turkish and Russian text needs no font on the server. Columns share
  the width by what they hold, the header band is on every page, a row taller than a page is continued, the page number has no
  word in it. The package keeps SkiaSharp's debugger symbols (300 MB) out of your output. No code change in an app.
- **A generated feature has two permissions (Tools).** `<plural>.view` opens the page and its reads; `<plural>.manage` opens create,
  change and delete. Until now `<plural>.view` opened all of them. Both are granted to the app's `Admin`, in all four seed
  forms. `new entity` has `--manage-permission`; `rollback` removes both. In a free-mode app a feature name whose permission
  belongs to one of the app's own pages (`Setting`, `Text`, `Error`) is refused.
  *Existing app:* its features keep working as before; to split one, `docs/cli.md`, "A feature generated before 2.59.0".
- **A password somebody else typed is good for one sign-in.** Console, normal apps (`AsdamirVault_307`) and free apps: the person
  sets their own before anything opens. An app generated before 2.59.0 signs in as before until its login page is updated.
- **The last administrator stays, also when two requests arrive together:** the last active super admin of the console, and the
  last administrator of a free app, are counted under a lock in the database.
- **A new vault's first password is random and printed once** by `db apply` (`AsdamirVault_309`); an existing vault is not touched.
- **An authenticator key the server cannot decrypt** is answered with a sentence, not a fault, and costs no attempt.
- **The console's antiforgery cookie is always `Secure`** and has its own name.
- **Free mode: Error Monitoring.** Warnings and errors of both tiers are kept in the app's own database and read on `/errors`;
  `ErrorLog:RetentionDays` (30) is applied hourly. New secret `ErrorLog:ServerKey` in both tiers.
- **Free mode: `asdamir secrets`** works on the app's own database, and **an ended session stays ended** after a Gateway restart.
- **Fixed:** the free-mode `rollback` on SQL Server read every database error as "nothing to remove".
- **Upgrade a free app:** run `db apply` before starting the new Gateway, set `ErrorLog:ServerKey`; steps in `docs/cli.md`.

## [Data 2.12.1 · Web 2.24.0 · Tools 2.58.0] — 2026-12-27 — a normal app is managed in one place, a free app manages itself

- **Data 2.12.1 — a Gateway that is disposed while it stops no longer fails its shutdown.** The central audit delivery
  read a token of a source that was already disposed; the entries it still held were then not written to the log
  either. Seen as an intermittent red of a generated app's own tests.

- **One action, one icon, in every page and app.** `AsdamirRowIcon` + `RowIcon` (Web) hold the drawings of the row-action
  buttons once; the console, the generated pages and the package's own components use them. "Delete" had four drawings,
  "make passive" two. `audit lint` rule **AUD014** refuses an icon button that draws its own.
  *Existing app:* its generated pages carry the old drawings, so `audit lint` goes red after the tool is updated:
  raise Asdamir.Web to 2.24.0 and replace the `<svg>…</svg>` inside each `asd-iconbtn` with the named icon.
- **A free-mode app manages its own menus, settings and texts.** Three pages for its `Admin`, on the app's own database (SQL
  Server and Oracle): `/menus`, `/settings`, `/texts`, with the permissions `menus.manage`, `settings.manage` and
  `texts.manage`. A passive parent hides its submenus, the Menus page itself cannot be lost, a setting is checked against what its
  reader accepts and says when it applies, a secret is only ever replaced, a changed text is shown without a restart.
  *Existing free-mode app:* one script, five files and a test to copy, then sign in again — `docs/cli.md`, "the app's own Menus, Settings and Texts pages".
- `ApiStringLocalizer.RefreshAsync()` (Web) reads every language again and replaces the held texts only when all were read.
- `AsdamirTextArea` no longer sticks out of its form on the right; two pills in one cell have a space between them.
- A form posted to an address that does not exist answers 404 with the page, not 400 (Web, `UseCompleteStatusPages`); the
  dashboard's welcome card no longer sticks out on the right; the time-zone note keeps a space before it.
- **Two apps on one vault each get their scripts applied.** `db apply` recorded a script of `db/admin-onboarding` by its file
  name, which is the same in every app (`seed_app_texts.sql`): the second app's counted as applied and its pages showed text
  keys. It is recorded as `<app code>/<file>` now. A row an older tool left under the bare name still counts when the content is
  the same; when it differs the script is reported as **NOT APPLIED**, and `--file <name>` applies it. `rollback app` removes the
  app's journal rows, so an app made again under the same code is set up in full.
- **A normal (commercial) app is managed only from AppManagement.** `new app` no longer writes Users and Roles pages, their
  controller, permissions and menus for it; its `Admin` keeps every permission of the app's own work. A free app is
  unchanged and keeps its pages. `seed_app_administration.sql` is now `seed_app_address.sql` (the app's address, for the
  reset mail).
- **AppManagement** does what those pages did for a normal app: a link to set a password, access to one app passive or active,
  roles while creating a person, the separation rules of an app.
  *Existing normal app:* its two pages stop working when the control plane is upgraded; nothing else in it changes.
  `app doctor` lists the files to delete, **`app remove-administration`** writes the script that takes the menus, grants and
  the two permissions out of the vault for that one app (`docs/cli.md`).

## [Tools 2.57.0] — 2026-12-27 — attacked, and hardened where it gave way

Needs Asdamir.Core 2.18.0, Asdamir.Data 2.12.0, Asdamir.Web 2.23.0, Asdamir.Payments 1.3.3 (and, for a commercial app, a
control plane with `AsdamirVault_293` and later). A two-day attack on isolated copies of the control plane and of
generated apps, both modes and both databases, is behind this release; what gave way is fixed below.

- **A second step can only be added by someone who proves the one they have.** Knowing the password was enough to enrol an
  authenticator over an SMS step; the code sent to the phone is asked first, at sign-in and on *My security*. New recovery
  codes and removal ask for a code, not the password. A set-up made under a password an app's administrator chose is
  removed when the owner takes the account back.
- **Guesses sent at the same moment cannot pass the lock**, a refused sign-in spends no recovery code, and a changed or reset
  password ends the sign-ins that wait for their second step. Changing the password inside an app needs a signed-in
  session or a code when the person has a second step: **an app generated earlier must be upgraded for that** ("Forgot
  password" works meanwhile).
- **Free mode:** an ended session is not renewed, and a copied refresh token ends the access tokens too. A sign-out link on
  another site does nothing.
- **Separation of duties for an app's roles:** an app declares permissions that may not meet in one person (one does,
  another approves); the database refuses it on every way in and the page says why. The app's `Admin` is not subject to it:
  an Admin does everything in their app. No rule declared = nothing changes; access that already breaks a new rule is
  listed, not taken.
- **`db apply --provider oracle` no longer fails over a table that was dropped earlier:** its triggers wait in Oracle's
  recycle bin and were reported as objects that do not compile.
- **Nobody gives a permission they do not hold, or acts on the account of somebody who holds more.** Upgrade: a limited
  helpdesk role can no longer give `Admin` or reset an Admin's password.
- **What a hostile caller can send.** A form planted in a page posts to the app only (`form-action 'self'`); a return
  address outside the site goes home, also through single sign-on; a checkout's return addresses must be the app's own;
  a logged value or an exception's text cannot start a log line of its own; an audit entry with an over-long value is cut
  instead of lost (Oracle refused the row, so the attempt left no trace); a billing webhook body over 1 MB is refused
  unread; a free app's single sign-on follows no redirect with the code and the secret; `AllowedHosts: *` outside
  Development is said at start.
- **The mobile app has the whole second step** — authenticator, recovery code, SMS, set-up on the same phone. An app
  generated before cannot show the set-up: upgrade it before a second step is required (`docs/mobile.md`).
- **Times are shown in one zone, which you choose** (`Display:TimeZoneId`), not the zone of the machine the Server runs
  on. An address that is no page answers 404 with the user's whole menu.
- The second-step page says what to do: the code in the authenticator app on the phone; the other ways in stand under
  the button.
- `asdamir db apply --file` applies one script of a folder; a commercial app's texts have a script of their own
  (`seed_app_texts.sql`) which adds what is missing and keeps what was translated.
- **An app generated for Oracle:** its own tests use an Oracle address that never resolves (it was SQL Server's form).
- Generated tests: `AuthorizationMatrixTests` (every endpoint without a sign-in and without the permission),
  `BillingReturnAddressTests`.
- Upgrade notes: `docs/cli.md`.

## [Data.Oracle 1.0.2] — 2026-12-27 — an unreachable database is an error, not a wait without end

- **When the Oracle server could not be reached, some of the requests that asked for a connection at the same moment
  never got an answer** — whatever the connection timeout. The driver's asynchronous open leaves callers waiting when
  several opens fail together (measured with 23.26.401: 20 callers, 46 of 100 opens answered on a refused port); its
  synchronous one answers all. The adapter opens through that, on a pool thread; a caller that gives up is let go.
  Applies to every app and control plane on Oracle. SQL Server is not affected.

## [Core 2.18.0 · Data 2.12.0 · Web 2.23.0 · Payments 1.3.3] — 2026-12-27

- **Core:** `WriteTo.SeparateEntries(…)`, `WarnWhenEveryHostIsAllowed()`, `CameThroughTrustedProxy()`; single sign-on
  takes `https` providers only, follows no redirect, and an address the provider has not verified links nobody; the
  business-hours rule reads the configured zone.
- **Data:** a malformed sender address fails at once with its reason; an attachment's name is never a path.
- **Web:** `DisplayTime` / `ToDisplayTime()`, `Display:TimeZoneId` (UTC when missing), `AsdamirGridColumn.IsInstant` (screen,
  search and exported file), `AsdamirTimeZoneNote`, `AsdamirPageBar.ShowTimeZone`, `UseCompleteStatusPages()`.
- **Payments:** the buyer's country header is believed only through a trusted proxy.

## [Tools 2.56.0] — 2026-12-26 — a second sign-in step with an authenticator app; access to an app is a membership

Needs Asdamir.Core 2.17.0 (and, for a commercial app, a control plane with `AsdamirVault_286`, `_287` and
`_289`–`_291`).

- **A second sign-in step in every generated app, both modes, both databases:** an authenticator app (QR
  set-up), ten one-time recovery codes, SMS, and an e-mail code as a fallback that an administrator is never
  offered. Each app says whether it asks (`TwoFactor:Required` = `none` / `admins` / `all`) and what it accepts
  (`TwoFactor:Methods`); the installation's floor for administrators is `TwoFactor:AdminFloor`. **As shipped
  nobody's sign-in changes**: administrators are reminded, not refused. A page *My security* sets it up; an
  administrator resets a lost one on the Users page.
- **One identity per person, access granted per app (commercial).** A person has one account and one password in
  an installation and enters an app only with an active role in it — also a super admin. An app's administrator
  adds a person by e-mail, gives and takes this app's roles and removes them from the app; the account of
  somebody who also has access elsewhere is changed by that person or by a platform administrator.
- **Free mode: a user with no active role no longer signs in** — password, second step, renewal and single
  sign-on alike. The migration prints the accounts this concerns.
- **Free mode: a wrong second-step code counts toward the account lock even after a right password**; the
  counter is cleared only when the sign-in is complete.
- `asdamir secrets rotate-key` carries people's authenticator keys. **Rotate with this version or later**: an
  older one leaves them under the old key.
- Upgrade notes, step by step: `docs/cli.md` → "the second sign-in step" and "access by membership".

## [Core 2.17.0] — 2026-12-26 — the building blocks of a second sign-in step

- `Asdamir.Core.Authentication.TwoFactor`: `Totp` (RFC 6238, each code accepted once), `RecoveryCodes`,
  `QrCode` (an SVG picture made in the process, no external service), `SecondStepPolicy` (an app's settings
  over the installation's floor). Nothing existing changed.

## [Tools 2.55.0] — 2026-12-26 — every generated app has its own Users and Roles pages; a permission is enforced, not only hidden

Needs Asdamir.Core 2.16.0 and Asdamir.Data 2.11.0 (and, for a commercial app, a control plane with
`AsdamirVault_276` and `_281`).

- **Users and Roles pages in every generated app, both modes, both databases.** An app's administrator
  manages the app's people inside the app (`/users`, permission `users.manage`; `/roles`, `roles.manage`)
  and has nothing in the console. Nobody makes themselves passive or takes a management permission from
  themselves; the app always keeps one active administrator; the role `Admin` cannot be deleted, made
  passive or lose a permission; a role somebody holds is not deleted. Commercial: the Gateway relays to new
  control-plane endpoints `api/admin/app-admin/*` under the caller's token. Free: served from the app's own
  tables (a new migration); a temporary password set by the administrator is the reset.
- **A commercial app's password-reset mail names the app and opens the app's own `/reset-password` page**
  (setting `App:PublicUrl`); with no usable address no mail is sent.
- **A page's permission is enforced by the Gateway and the Server, not only hidden in the menu.**
  `AddPermissionPolicies()` (Core 2.16.0) answers every `perm:<code>` policy; generated controllers and pages
  carry `perm:<plural>.view`. Before, a signed-in user without the permission could open the address.
- **A user's own sign-out ends that session's access token (commercial).** The Gateway refuses a token whose
  session the control plane lists as ended (`ISessionCutoffs.IsSessionEnded`, Data 2.11.0).
- **What the first user of a generated app saw, fixed:** a not-found page of the app's own; sign-in,
  change-password, home, payment and audit-trail pages reworded and laid out; number fields keep to their
  range; billing answers 204/304 are relayed as they are; a free-mode app says that password reset by mail is
  not available instead of failing; 12 texts added to the three seeds.
- Fixed, free mode: a token issued in the same second a session was ended stayed valid.

**Upgrade (existing apps, both modes):** run `asdamir app doctor`, copy the files it lists from a freshly
generated app, then follow the note in `docs/cli.md` ("the app's own Users and Roles pages"). Free: add the
two `Program.cs` lines and apply the new migration. Commercial: point `forgot-password` at
`app-forgot-password`, add the `reset-password` action, and apply
`db/admin-onboarding/seed_app_administration.sql` to the vault — **doctor does not compare that folder, so
this step is not listed by it.**

## [Core 2.16.0] — 2026-12-26 — `AddPermissionPolicies()`, `AppAdministrationRules`

- `AddPermissionPolicies()`: one registration answers every `perm:<code>` authorization policy from the
  token's permissions.
- `Asdamir.Core.Administration.AppAdministrationRules` (+ `AppAdminRole`, `AppAdminUser`): the rules an app's
  own user and role administration keeps, shared by the control plane and a free-mode Gateway.
- `IJwtService.IssueSessionTokens`: a token pair that carries a session id (`sid`).

## [Data 2.11.0] — 2026-12-26 — ended sessions by id; settings reload on demand

- `ISessionCutoffs.IsSessionEnded(sessionId)` (default body: `false`) and
  `CentralSessionCutoffsResponse.EndedSessions`: a Gateway refuses the token of a session its user signed out.
- `DynamicConfigurationProvider.ReloadNowAsync()`: read the settings table now instead of at the next interval.

## [Data.Oracle 1.0.1] — 2026-12-26 — a list with large-text columns is read in batches

- Every CLOB / NCLOB / BLOB cell was its own call to the server: a list of 400 rows was 403 calls, and the
  console's text table (about 1300 rows a language) was read that way for every refusal the API worded. The
  first 32 KB of a large text now comes with its row; a longer one is still read whole.

## [Web 2.22.2] — 2026-12-26 — the toaster does not stack the same message; number input keeps to its range

- `AsdamirToaster`: a message already on screen is not shown a second time.
- `AsdamirNumberInput`: a typed value outside `Min`/`Max` is brought back into the range.

## [Tools 2.54.0] — 2026-12-26 — a refusal from a generated Gateway is in the user's language; `--billing` commercial apps pass their own tests

Needs Asdamir.Core 2.15.0.

### Fixed
- **A generated page showed "One or more validation errors occurred." and "Not Found" in every language** when
  its Gateway refused a save (measured in a browser, both modes, Turkish and Russian). An unhandled failure
  was already worded correctly; an answer a controller returns itself never passes the exception handling.
  The generated Gateway now calls `AddProblemDetailsTexts()`. Two texts in three languages —
  `error.validation.failed`, `error.error.conflict` — are seeded for every managed app (`AsdamirVault_264`,
  both databases) and in a free-mode app's seed.
- **A commercial app generated with `--billing` failed its own test**
  `Every_audited_write_endpoint_whose_route_carries_a_value_names_its_target`: the billing proxy's POST named
  no audit target. It is recorded as `billing.write` against the operation now. The existing test for this
  combination built the app and never ran its tests.

### Tests
- Every value pair of `--mode` / `--billing` / `--db` / `--vault-provider` is generated, built and has the
  app's own tests run, or is refused for an asserted reason. Gate `NewAppOptionPairsGateTests` (default
  suite) reads the options from the command: a new option or value without a claimed test fails.
- The note for giving an older generated page its export was applied in free mode too: no step missing; one
  sentence about what still differs was corrected.

### Upgrade notes
- In the Gateway's `Program.cs` add `builder.Services.AddProblemDetailsTexts();` after
  `AddGlobalExceptionHandling()` (`asdamir app doctor` lists it). A commercial app needs nothing else once
  the control plane has `AsdamirVault_264`. A free-mode app adds a migration that upserts the six rows of
  `error.validation.failed` and `error.error.conflict` (copy them from a newly generated app's management
  seed). Code or tests that read the English titles read `errorKey` instead. Measured on an app generated by
  Tools 2.53.0 in both modes: after the pins and the one line, tests, the four audits and doctor are clean.
  Doctor does NOT list the six seed rows a free-mode app is missing — add them by this note.
- A commercial `--billing` app: in `src/<App>.Gateway/Controllers/BillingController.cs` add
  `[<App>.Gateway.Audit.AuditAction("billing.write", "Billing", TargetRoute = "path")]` above `PostProxy`.

## [Core 2.15.0] — 2026-12-26 — `AddProblemDetailsTexts()`

### Added
- `AddProblemDetailsTexts()` / `ProblemDetailsTextFilter`: a refusal an MVC controller returns the ordinary
  way (`NotFound()`, `Conflict()`, `BadRequest()`, `ValidationProblem(ModelState)`, the automatic validation
  answer) gets the text of `error.<key>` in the caller's language, with `errorKey` and `userLanguage` — the
  same language rule and fallback as the exception handling. Only a title the framework wrote is replaced.
  Opt-in; `AddGlobalExceptionHandling()` alone behaves as before. Minimal-API endpoints are not covered.

## [Data 2.10.1] — 2026-12-26 — the mail dispatcher no longer drops an attachment it cannot read

### Fixed
- `MailDispatcher` read the attachment list (`AttachmentsJson`) with case-sensitive property names: only
  `FileName` / `ContentBase64` were found. A list written in camelCase — the spelling the class's own comment
  documented — gave entries without a name, each was skipped, and **the mail was sent without its files and
  without an error**. Names are read without regard to case now.
- An entry without a file name or content is a permanent failure of the message, not a skip; an unreadable
  content type falls back to `application/octet-stream` instead of failing the build of the mail.
- No test had ever sent a message with a file, a copy or a second recipient through the dispatcher; six do now.

### Upgrade note
Nothing to change. An app that writes `AttachmentsJson` itself and is still on Data 2.10.0 or earlier must
use PascalCase names until it takes this package.

## [Tools 2.53.0] — 2026-12-25 — a generated app words an unhandled error in the user's language

- **Fixed: every unhandled error in a generated app was one English sentence.** A commercial Gateway registered
  nothing its exception handling could read a text with, and no generated app — commercial or free — had a text
  for any error key the handling names. Whatever went wrong and whatever language the page showed, the user
  read "An unexpected error occurred. Please try again."
- **New (commercial apps): `Http/CentralErrorTexts.cs`.** The Gateway reads its app's texts from AppManagement
  (the endpoint its pages are already served from), once per language, kept five minutes; a read that fails
  or comes back empty is retried after thirty seconds and never delays an error answer by more than three.
  The twelve texts are seeded in AppManagement once for every app (its migration `AsdamirVault_258`).
- **New (free mode): the same twelve texts in the app's own seed**, SQL Server and Oracle.
- **Upgrade note — an existing commercial app.** `asdamir app doctor` lists both steps:
  1. copy `src/<App>.Gateway/Http/CentralErrorTexts.cs` from a freshly generated app (change the namespace);
  2. in the Gateway's `Program.cs`, after the `appmgmt` client:
     `builder.Services.AddSingleton<Asdamir.Core.Contracts.ILocalizationService, <App>.Gateway.Http.CentralErrorTexts>();`
- **Upgrade note — an existing free-mode app.** Add the twelve `error.*` rows of a freshly generated app's
  `*__freemode_management_seed.sql` as a new migration of your own (your Gateway already reads its texts).
  `app doctor` does not list this step: the seed file's name is the same in both versions.

## [Core 2.14.0] — 2026-12-25 — a database failure is called "connection" only when it is one

- **Changed: the error key of an unhandled database exception.** Every `DbException` used to get
  `database.connection.error` — also a stored procedure that did not exist. The key is now
  `database.connection.error` only when the driver's error number says the database could not be reached or
  signed in to (SQL Server and Oracle; measured with the real drivers: a refused sign-in, an address nothing
  listens on), and **`database.error`** for everything else — a missing procedure, a constraint, a deadlock,
  a timeout, any other driver.
- **Upgrade note.** Seed a text for `error.database.error` wherever you seeded
  `error.database.connection.error`; without one the caller sees the generic sentence. A filter or an alert
  on `database.connection.error` now matches only real connection failures. Rows already logged keep their key.

## [Tools 2.52.0] — 2026-12-24 — a generated page sorts, searches and exports

No package pin changes. No database change: the grid's own texts (search, export, copy, print) are component
texts, already seeded for every app in both modes.

### Changed
- **A generated page lists with the grid's column model.** `new page` / `new feature` write one column per
  field (`BuildColumns()` in `@code`) beside the cells: a click on a heading sorts by that column, the grid's
  search box looks in every column, and the list has an **Export** menu — copy, CSV, Excel, print, PDF — of the
  rows the search left, without the actions column. A date is exported as a date, a number as a number, a
  yes/no in the reader's language. Until now the page wrote its own header and search box and had no export,
  so the export observer of Tools 2.51.0 had nothing to report on a generated page; it does now
  (`data.export`: the page, the format, the number of rows).
- The page's **New** and **Refresh** buttons sit in the grid's toolbar, on one line with the search and the
  export. When the list cannot be read, the message is shown with a **Refresh** button of its own.
- **The two row icons show what they do on hover** (`title` beside `aria-label`).
- A new app's `CLAUDE.md` says both rules: a list gives the grid its columns, and a row's icons come in one
  order, each with a hint.

### Upgrade
Nothing is required: a page generated earlier keeps working as it is and is not touched by `app doctor`. To give
such a page sorting and export, see `docs/cli.md` → "`asdamir new page` — the list" (five edits on the page,
measured on a page generated by 2.51.0).

Proven by: `APage_ListsWithTheColumnModel_…` (the generated text, four mutations red) and
`The_feature_page_searches_sorts_and_exports_and_the_export_is_in_the_central_trail` (a browser, both mixed
database directions: search, sort both ways, the CSV's content, the entry in the central trail; control — the
open export menu records nothing; two mutations red).

## [Tools 2.51.0] — 2026-12-23 — a generated app's trail says what changed and records exports

New apps pin `Asdamir.Web` `2.22.0`.

### Added
- **An edit's audit entry says what changed.** A generated controller's `Update` reads the row first and
  calls `AuditNote.SetChanged(HttpContext, before, dto)`: the entry's payload lists the fields that differ,
  each with what it was and what it became (`{ "changed": { field: { from, to } } }`) — the shape
  AppManagement's Audit Trail shows as a Field / Before / After table, so a commercial app's edits appear
  there with nothing more to do. Compared: the DTO's simple properties; `Id`, the fields the app maintains
  itself (`CreatedAtUtc`, `UpdatedAtUtc`, `CreatedBy`, `UpdatedBy`, `TenantId`, `RowVersion`), lists and nested
  objects are left out.
- **Values can be kept out of the trail.** In a commercial app an audit entry leaves the app's database for
  AppManagement's central trail. `[AuditHidden]` on a DTO property writes `***` for that field's values (the
  entry still says the field changed); the setting `Audit:RecordChangedValues = false` does it for every field.
- **Exports are recorded.** The Server registers `ExportObserver` (Asdamir.Web 2.22.0's
  `IGridExportObserver`): every copy, print, CSV, Excel and PDF an `AsdamirGrid` makes is reported to
  `POST gateway/audit/exports` and held in the trail as `data.export` — the page, the way it left, the
  number of rows and the column titles, under the signed-in user; never the content. (A generated page has
  no export button of its own; this covers the grids you give one.)
- `AuditNote.Set(HttpContext, targetId, payload)` for a hand-written endpoint that wants to name its target
  or add a detail to its entry.

### Fixed
- **Free mode: a menu under a passive menu stayed in the navigation.** A menu is offered only while it and
  every menu above it are active (SQL Server and Oracle) — the same rule the control plane's navigation follows.
- Free mode's sample plans are named Standard / Plus, as the control plane's are (new apps only).

### Upgrade
For an app generated by an earlier tool. Steps 1–2 are enough to build and run; without 3–4 the app keeps
working and its trail stays as it was.
1. Raise `Asdamir.Web` to `2.22.0` in `Directory.Packages.props`.
2. Run `asdamir app doctor` and replace the files it lists as different or missing — among them
   `Audit/Audit.cs` (the Gateway), `Controllers/AuditExportsController.cs` (the Gateway) and
   `Auth/ExportObserver.cs` (the Server).
3. In the Server's `Program.cs`, after the line that registers `GatewayTokenAuthenticationStateProvider`, add:
   `builder.Services.AddScoped<Asdamir.Web.UI.Services.IGridExportObserver, <App>.Server.Auth.ExportObserver>();`
   (doctor lists it until it is there).
4. In each entity controller's `Update`, read the row before the update and record the difference:
   ```csharp
   var before = await _service.GetByIdAsync(id, ct);
   var ok = await _service.UpdateAsync(dto, ct);
   if (ok && before is not null) <App>.Gateway.Audit.AuditNote.SetChanged(HttpContext, before, dto);
   ```
   Mark a DTO property `[AuditHidden]` (namespace `<App>.Gateway.Audit`) when its value must not reach the trail.
- A free-mode app: the navigation fix is in `db/migrations` of a NEW app. For an existing one, copy the
  procedure `Menu_GetByUserPermissions` from a freshly generated app's management procedures into a new
  migration of your own. The plan names are sample data: rename yours if you wish.
- An entity added with `asdamir new entity` AFTER step 2 gets the call by itself; before step 2 the command
  writes the controller without it (the app's audit file has no `AuditNote` yet) so that it compiles.

## [Web 2.22.1] — 2026-12-25 — a row's icon buttons look the same on every row

- **Fixed: on every second row of a table the action buttons had no disc.** The button's background and the
  alternate row's background were the same colour (`--asd-surface-muted`), so the edit / delete icons of an
  even row read as a different, bare kind of button. On such a row the disc takes the plain surface colour.
  CSS only; nothing to change in an app beyond the package version.

## [Web 2.22.0] — 2026-12-23 — a grid tells the host when its data leaves

### Added
- **`IGridExportObserver`** (optional). Register one and `AsdamirGrid` tells it after every export — copy,
  print, CSV, Excel, PDF — for every grid of the app: the format, the number of rows, the grid's file and
  sheet name and the column titles (`GridExportNotice`). Meant for an audit entry: the exports of a
  client-mode grid are made in the app's own process and no API sees them. It is called after the export
  succeeded, on the server; a refused or failed export is not reported; an exception it throws is logged and
  does not undo the export. With none registered nothing changes. See `docs/ui-components.md`.

## [Tools 2.50.0] — 2026-12-22 — an installation may mix SQL Server and Oracle

### Proven
- **AppManagement on one product, an app on the other — both directions run end to end.** The two were always
  separate options of `new app` (`--db`, `--vault-provider`); the browser tests now run each mixed direction
  through the real path (sign-in answered by the vault's product, the feature page's rows read from the app's).

### Fixed
- **`db apply` kept its lock on a SQL Server database for as long as the process lived** (the session-owned lock
  was on a pooled connection). Invisible when each command is a process of its own; a caller that ran two
  commands in one process got a 60-second wait and "another db apply is already running".

### Added
- The registration script `new app` writes tells AppManagement which database product the app's own data is on
  (shown on its Apps screen). Against an AppManagement that does not know the field yet, the step is skipped
  with a note.

### Upgrade
- Nothing to change in an existing app. To have an existing app's database shown in AppManagement, choose it on
  the app's edit dialog there.

## [Tools 2.49.0] — 2026-12-21 — generated lists show numbers in the reader's culture; the editor names one record

Three defects seen on asdamir.com's own screenshots of a freshly generated app:

### Fixed
- **A generated list printed a `decimal` with four places** (`119,0000`): the column is `DECIMAL(18,4)` and the
  page wrote the raw value. A number is now shown in the reader's culture — a whole number with group
  separators (`N0`), a decimal with two to four places (`#,0.00##`): `119,00`, `1.250`, `0,1234`.
- **The editor's and the delete dialog's title named the list, not the record** ("New Products"). They read a
  new key, `Page.<Entity>.Item`, seeded by `new page` / `new feature` in all three cultures (with the entity
  name, like `Field.*` — translate it). Commercial, free mode and Oracle seeds alike. `rollback <Name>` of a
  free-mode feature removes it with the page's other texts, on SQL Server and on Oracle.
- **`new app`'s starter-admin box lost its right edge** on its first two lines; the frame now sizes to its
  longest line.

### Upgrade
- **Nothing to do for existing pages** — a generated page is the app's own file and keeps working as it is.
  A page generated after the upgrade gets both changes and seeds its own `Page.<Entity>.Item`.
- To give an existing page the same: in its `<Plural>List.razor`, write a number cell as
  `@row.Price.ToString("#,0.00##")` (an `int`/`long` as `ToString("N0")`), and in the two modal titles replace
  `L["Page.<Entity>.Title"]` with `L["Page.<Entity>.Item"]` — then seed that key in the three cultures (the
  page's `localize_<plural>.sql` shows the form), or the title shows the raw key.

## [Tools 2.48.0] — 2026-12-20 — an Oracle app's own rules file says how to write for Oracle; generated apps pin `Asdamir.Data.Oracle` 1.0.0

### Added
- **The `CLAUDE.md` that `asdamir new app --db oracle` writes has a section "This app's database is Oracle":**
  the rules a hand-written migration or procedure must follow there (how a procedure is shaped to fit the
  call the repository makes, the type of a time parameter, the empty text, exact comparison, NULL ordering,
  reserved names, compile errors). A SQL Server app's file is unchanged.

### Changed
- A newly generated Oracle app references `Asdamir.Data.Oracle` **1.0.0**.

### Upgrade
- **An existing app generated with `--db oracle`:** raise `Asdamir.Data.Oracle` to `1.0.0` in
  `Directory.Packages.props` (nothing else changes — the package's API is the same as 0.9.0). Its `CLAUDE.md`
  is the app's own file and is not replaced; copy the "This app's database is Oracle" section from a newly
  generated Oracle app if you want it. Nothing to do in a SQL Server app.

## [Data.Oracle 1.0.0] — 2026-12-20 — `Asdamir.Data.Oracle` is 1.0

### Changed
- **1.0.0 — the API is stable.** No type or member changed since 0.9.0. The package was published at 0.9 while
  only the control plane ran on it; since then the generated apps (commercial and free mode, with billing),
  `add field`, `rollback` and the CLI's vault commands have been built on it and proven against a real Oracle
  Database 23ai, which is what 1.0 was waiting for.
- The package's README gained "Rules that bite" — what to know when writing a procedure for Oracle.

## [Tools 2.47.0] — 2026-12-20 — `verify-signatures` no longer calls valid signatures invalid; the vault commands on Oracle

### Fixed
- **`asdamir audit verify-signatures` reported every correctly signed record as INVALID** (and exited `1`) on a
  ledger that writes hash version 2 — which a new installation does. An agent signs its record in the
  version-1 layout whatever version the ledger stores the row in; the command rebuilt the signed bytes in the
  row's version. The console's signature column was correct all along. Nothing in any ledger was wrong and
  nothing needs repairing: an INVALID reported by an earlier version on a version-2 row should be re-checked
  with this one. Rows stored in version 1 were always judged correctly.

### Added
- **`secrets rotate-key`, `secrets encrypt-plaintext` and `secrets upgrade-legacy` on an Oracle vault**
  (`--vault-provider oracle`). The connection string is the whole target (`--connection`, or
  `ASDAMIR_VAULT_CONNECTION` to keep the password off the command line); `--server`, `--database`, `--user`
  and `--password` are refused there. The keys, the dry-run, `--apply`, the single transaction and the exit
  codes are unchanged.
- **`audit verify-signatures` on an Oracle vault** (`--vault-provider oracle`).

### Upgrade
- Nothing to do in any app: no template changed.

## [Tools 2.46.0] — 2026-12-20 — free-mode billing on Oracle; a free-mode billing app passes its own tests

### Added
- **`--billing` with `--mode free --db oracle`.** It was refused; a free-mode app on Oracle now gets the billing
  tables (plans, billing accounts, subscriptions, invoices, payment methods, the webhook journal), the eighteen
  procedures the local billing store calls, the three starter plans, and the Payment page's permission, menu
  and texts — all in the app's own Oracle schema. The billing code is the same as on SQL Server.

### Fixed
- **Every `new app --mode free --billing` app (any database) was generated with one failing test of its own**
  (`AuditTrailTests.Every_audited_write_endpoint_whose_route_carries_a_value_names_its_target`): the webhook
  endpoint `POST gateway/billing/webhooks/{provider}` named no target for the audit trail. A delivery is now
  recorded against the provider that sent it (`[AuditAction("billing.webhook", "PaymentProvider", TargetRoute = "provider")]`).
  Nothing was wrong with the webhook itself; its audit entries simply had an empty target.

### Upgrade
- **An existing free-mode app generated with `--billing`:** in `src/<App>.Gateway/Controllers/BillingWebhookController.cs`,
  add above `public async Task<IActionResult> Receive(...)`, under `[HttpPost("{provider}")]`:
  `[<App>.Gateway.Audit.AuditAction("billing.webhook", "PaymentProvider", TargetRoute = "provider")]`
  (use your Gateway's namespace). `asdamir app doctor` lists the file until the line is there, and the app's
  own `AuditTrailTests` pass afterwards. Nothing to do in any other app.

## [Tools 2.45.0] — 2026-12-20 — a free-mode app on Oracle; the first entity of an app is applied

### Added
- **`asdamir new app <Name> --mode free --db oracle`.** A free-mode app's one database can be Oracle (23ai and
  later). Its users, roles, permissions, menus, texts, settings, single sign-on links and audit trail are
  Oracle tables and PL/SQL procedures in the app's own schema; the Gateway's C# is the same as on SQL Server
  and reads its settings from Oracle. `new page` / `new feature` write the page's menu, permission and texts
  in the Oracle form, and `rollback <Name> --connection …` removes them together with the table. The seed's
  rows — permissions, settings and about a thousand texts in three languages — are the rows of the SQL Server
  seed, written as PL/SQL when the app is generated, so the two are seeded from one list.

### Fixed
- **The first `new entity` / `new feature` of an app was generated and then not applied** ("Migrations directory
  not found", exit `1`) when the connection came from the Gateway's secret or the `ConnectionStrings__Default`
  environment variable — on SQL Server and Oracle alike. The files were written; running the command again, or
  `asdamir db apply --migrations src/<App>.Gateway/db/migrations`, applied them. The command now applies them
  the first time. Naming the connection on the command line was not affected.

### Behaviour to know
- `--billing` together with `--mode free --db oracle` is refused (exit `64`, nothing written): the free-mode
  billing tables and procedures have no Oracle form yet. Commercial `--billing` on Oracle is unaffected.
- A free-mode app on Oracle is applied with `asdamir db apply --provider oracle --migrations db/migrations`;
  the schema's user is created by a DBA (there is no `--create-database` for Oracle).

### Upgrade
- Nothing to do in an existing app: no file of a SQL Server app, and no file of a commercial Oracle app, changed.

## [Tools 2.44.0] — 2026-12-20 — `add field` and `rollback` on an app whose own database is Oracle

### Added
- **`asdamir add field` on an Oracle app.** It was refused; it now writes the Oracle form of its migration — a
  PL/SQL block that asks the catalog before `ALTER TABLE <Plural> ADD (…)`, so applying it twice changes
  nothing — and applies it with the Oracle runner. A name Oracle reserves is quoted. A required number or flag
  defaults to `0`, a required time to the current UTC time, a required identifier to a new one per row. The
  "not updated" list is worded for PL/SQL (`p_<Field> IN <type>`, `CREATE OR REPLACE`).
- **`asdamir rollback <Name> --connection "<Oracle connection>"` removes the entity from an Oracle app's
  database**: its table, its five procedures and its create/seed journal rows (it used to print what to drop by
  hand). The same evidence rule decides whether the table is this entity's.

### Behaviour to know
- **A required text column is refused on Oracle** (exit `64`, nothing written): an empty text is NULL there, so
  the rows a table already holds would have no value. Pass `Name:string?`, or add the column by hand with the
  default you choose.
- **The rollback's database steps are not one transaction on Oracle** — it commits at every `DROP`. Each step
  is `IF EXISTS` and the journal rows go last, so a run that stopped is finished by running it again.
- On an Oracle app `rollback` refuses `-S`/`-d`/`-U`/`-P` and a connection string the Oracle driver cannot read
  (exit `64`, nothing removed).
- `rollback app` still leaves an Oracle app's schema in place, on purpose: it is a user a DBA created.

### Upgrade
- Nothing to do in an existing app: no template changed.

## [Tools 2.43.1] — 2026-12-20 — `db apply` on an app's vault scripts names the vault; the dashboard count is real

### Fixed
- **`asdamir db apply --migrations db/admin-onboarding` used the app's own connection.** With no connection on
  the command line the tool read the Gateway's `ConnectionStrings:Default` secret before the environment, so on
  an app whose secret was set (the normal state after `new app`) the registration script was run against the
  app's own database. It failed on the first vault table and registered nothing — no data was changed, but the
  documented command did not work. For that folder the app's secret is no longer read: the vault is named by the
  `ASDAMIR_VAULT_CONNECTION` environment variable (else `ConnectionStrings__Default` from the environment) or
  by `--connection`; with none, the command stops with exit 64 and says how to name it. Both database products.
  Found by the first run of a whole installation on Oracle.
- **The generated dashboard showed "2" demo items whatever the database held**, and "OK" without asking
  anything. `Home.razor` now asks the Gateway (`gateway/demo-items/count`) on each visit and shows the answer;
  when the Gateway does not answer, both cards show a dash. Two generated tests cover it.

### Upgrade note
- `Home.razor` is the app's own file; `app doctor` does not compare it. To take the real count, replace the two
  `dash-stat-value` lines and add the `@inject` lines and the `@code` block from a newly generated app, and
  copy `HomePageRenderTests.cs` from it. Nothing else changes for an existing app.

## [Tools 2.43.0] — 2026-12-20 — `new app --db oracle`: a commercial app whose own database is Oracle

### Added
- **`asdamir new app <Name> --db sqlserver|oracle`** (default `sqlserver`; Oracle Database 23ai and later,
  commercial mode). With `oracle` the app's own schema — the demo table, the demo rows and the background-run
  store — is written as PL/SQL, the Gateway references `Asdamir.Data.Oracle` (0.9.0) and registers its
  connection factory, and `--vault-provider` defaults to `oracle`. The generated C# does not change: a
  repository's stored-procedure calls are carried out by the Oracle connection.
- **`new entity` / `new feature`** write an Oracle migration for such an app (read from the app's manifest,
  `"database"`): Oracle column types, reserved table and column names quoted, the CRUD procedures in PL/SQL;
  `--apply` runs the Oracle runner.
- `app doctor` generates its reference for the database products the app records.

### Not available yet on an Oracle app
- `--db oracle --mode free` and `add field` are refused (exit 64, nothing written); `rollback <Name>` leaves
  out the table step and `rollback app` the database step, each saying what to drop by hand.

### Changed
- `--vault-provider` has no fixed default any more: `sqlserver`, or `oracle` when `--db` is `oracle`.
- `.asdamir/template.json` records `"database"`. An app without it is a SQL Server app.

## [Data.Oracle 0.9.0] — 2026-12-20 — first publication of `Asdamir.Data.Oracle`

### Added
- **`Asdamir.Data.Oracle`** — Oracle Database (23ai and later) behind `IDbConnectionFactory`, as a sixth,
  separate package so that an app on SQL Server does not carry the Oracle driver. `OracleConnectionFactory`'s
  connections carry out the stored-procedure calls a repository makes for SQL Server unchanged: `dbo.X` is
  called as `X`, a parameter `name` is bound to `p_name`, each result set is an `OUT SYS_REFCURSOR`, a `Guid`
  is `RAW(16)` (`OracleGuid`), a `bool` is `NUMBER(1)`, text compares without regard to case.
  `AddOracleDataAccess` registers it. See `docs/fundamentals/data-access.md` → Oracle.
- **0.9, not 1.0:** the API may still change. The generated-app templates do not use it yet.

## [Tools 2.42.0] — 2026-12-20 — an Oracle vault: `rollback`, `rollback app` and `localization verify`

### Added
- **The three commands that work on an AsdamirVault do so on Oracle:** `rollback <Name> --vault-connection`
  removes the feature's menu, permission and grants (the app's own only, one transaction);
  `rollback app <Name> --vault-connection` removes the app's registration and every row scoped to it through
  the vault's own procedure; `localization verify` compares the tree's seed files with the vault's texts.
- **`--vault-provider sqlserver|oracle`** on those three commands. Default: what `new app` recorded in the app
  (`.asdamir/template.json`), else `sqlserver`. Any other value is refused (exit 64).

### Changed
- `rollback <Name> --vault-connection` for an app on an Oracle vault is no longer refused (2.41.0 refused it).
- `localization verify` against an Oracle vault needs a full connection string; the SQL Server flags
  (`--server`, `--database`, `--user`) are refused there (exit 64).

## [Tools 2.41.0] — 2026-12-19 — an Oracle vault: the billing seed and the page / feature seeds

### Added
- **The other scripts a commercial app runs against an AsdamirVault on Oracle are written as PL/SQL too:** the
  billing seed (`new app --vault-provider oracle --billing` — refused in 2.40.0) and the two seeds of
  `new page` / `new feature` (`seed_menu_<plural>.sql`, `localize_<plural>.sql`). They write the same rows as
  their SQL Server forms, refuse an app that is not registered, and change nothing on a second run.
- `new app` records the vault's product in `.asdamir/template.json` (`"vaultProvider"`); `new page` and
  `new feature` read it. `new feature --vault-connection` applies its seeds to an Oracle vault.

### Changed
- `rollback <Name> --vault-connection` is refused (exit 64) for an app on an Oracle vault instead of trying the
  SQL Server cleanup: removing a feature's menu and permission from an Oracle vault is not available yet.

### Upgrade note
- An app generated by Tools 2.40.0 with `--vault-provider oracle`: add `"vaultProvider": "oracle"` to its
  `.asdamir/template.json`. Without it `new page` / `new feature` write their vault seeds for SQL Server.

## [Tools 2.40.0] — 2026-12-19 — `new app --vault-provider oracle`: a commercial app's registration script for an Oracle vault

### Added
- **`asdamir new app <Name> --vault-provider sqlserver|oracle`** (default `sqlserver`). With `oracle`,
  `db/admin-onboarding/register_<app>.sql` is one PL/SQL script for an AsdamirVault that runs on Oracle: it
  registers the app and seeds its permissions, Admin role and grants, starter admin, Dashboard menu, settings
  and texts (tr-TR / en-US / ru-RU) — the same rows the SQL Server script writes. Apply it with
  `asdamir db apply --provider oracle --migrations db/admin-onboarding`. It refuses to run with the placeholder
  client secret, and a second run changes nothing that is already there.
- Refused before anything is written (exit 64): `--vault-provider oracle` together with `--mode free` or
  `--billing` (the billing seed has no Oracle form yet), and any other value.
- Nothing changes without the option. The app's own database is SQL Server in both cases. See `docs/cli.md` →
  `asdamir new app`: an AsdamirVault on Oracle.

## [Data 2.10.0] — 2026-12-19 — the database settings source can read an Oracle table

### Added
- **`DatabaseConfigurationOptions.Provider`** (`SqlServer` by default, or `Oracle`). `AddDatabaseConfiguration`
  writes its one query for that product: on Oracle without the schema prefix and brackets and with `:appId` as
  the parameter. Scope, the rows for every app, switched-off rows, protected keys and decryption behave the
  same on both. On Oracle the connection factory passed in must be the Oracle data package's (not published
  yet); any other provider value is refused when the source is added. Nothing changes for an existing host.

## [Tools 2.39.1] — 2026-12-19 — `audit seeds` reads an Oracle script's procedures as procedures

### Fixed
- **`asdamir audit seeds` reported the text writer's own `MERGE` in an Oracle script as an ad-hoc seed (AUD018).**
  The gate exempts a write inside a routine body and found the body by its SQL Server batch (`GO`) and by
  `CREATE [OR ALTER]`; an Oracle script has neither. A PL/SQL unit — `CREATE OR REPLACE PROCEDURE …` up to the
  line holding only `/` — is now read as one routine, and a raw write AFTER that line is still a finding.

## [Tools 2.39.0] — 2026-12-19 — `db apply` runs Oracle scripts (`--provider oracle`)

### Added
- **`asdamir db apply --provider oracle`** — the journaled, once-each migration runner for an Oracle schema
  (Oracle Database 23ai and later). Scripts are written the way SQL\*Plus reads them (`;` ends a statement, a
  line holding only `/` ends a PL/SQL unit). A script's row changes are committed together with its journal row;
  a procedure that does not compile fails its script (Oracle itself answers "created"); one apply at a time per
  schema; `DBMS_OUTPUT` lines are printed. See `docs/cli.md` → `db apply` → Oracle.
- This is the runner only. The framework's own schema and the scripts of generated apps are still SQL Server
  scripts; Oracle versions of them are in progress.

### Changed
- The tool now carries the Oracle driver (Oracle.ManagedDataAccess.Core 23.26), so the package is larger.
  Nothing changes for SQL Server: without `--provider`, `db apply` behaves as before.

## [Tools 2.38.1] — 2026-12-19 — `app doctor` no longer calls a migration missing that the app keeps under its Gateway project

### Fixed
- **`app doctor` (2.37.0–2.38.0) compared the template's migrations with the app's root `db/migrations` only.** An
  app generated by an earlier tool keeps some of them under `src/<App>.Gateway/db/migrations`; doctor reported
  those as MISSING MIGRATIONS (found on the first real app it was run on). It now reads every `db/migrations`
  folder of the app, and no folder whose path has a part starting with a dot (a worktree or a backup copy).
- **The 2.37.0 upgrade note left a commercial app's own `audit localization` red** (seven sign-in texts the new
  page uses and the note never mentioned). The 2.37.0 note below now has the step.
No template change; nothing to do in a generated app.

## [Tools 2.38.0] — 2026-12-18 — a generated Server is "ready" only once it has read its texts

### Fixed
- **`/health/ready` of a generated Server answered 200 as soon as the process was up**, while its pages still
  showed text keys (the texts are read from the Gateway in the background). A load balancer or a start script
  that waited for it sent people to those pages. It now answers 503 until the texts were read once
  (`TextsLoadedHealthCheck`, tag `ready`). When the Gateway cannot be reached for a minute it answers 200
  *degraded*, so the Server is not kept out of service and can show its own error page. `/health` and
  `/health/live` ask nothing, as before. Both modes.
- **A Server that started before its Gateway kept showing text keys.** The text client answers an empty list when
  the Gateway cannot be reached, and the warm-up took that as done. An empty read is now a failed read: the Server
  asks again (2 s, 4 s … at most 30 s apart) until texts arrive.
- New generated test file `tests/<App>.Server.Tests/ReadinessTests.cs` (five cases, no host needed).

### Upgrade (an app generated by Tools ≤ 2.37.0) — measured on an app generated by 2.37.0, both modes
1. Run `asdamir app doctor` and take what it lists: the framework-owned
   `src/<App>.Server/Services/LocalizationWarmupService.cs` (replace — this alone is safe and already brings the
   retry after an empty read; the Server starts without the lines below), and in the Server's `Program.cs` the
   `LocalizationWarmupState` registration with `.AddCheck<…TextsLoadedHealthCheck>("texts", tags: ["ready"])` on
   `AddHealthChecks()`, `Predicate = check => check.Tags.Contains("ready")` on `/health/ready`, and the
   `healthAsksNothing` options on `/health` (without them `/health` would start asking the new check too).
2. Optional: copy `tests/<App>.Server.Tests/ReadinessTests.cs` from a freshly generated app.
3. If something outside the app waits for `/health/ready`, expect up to a few seconds of 503 at start.
No package pin changes.

## [Web 2.21.1] — 2026-12-18 — a text change no longer turns every text of a generated app into its key

### Fixed
- **`ApiStringLocalizer` serves the last map it had while the new one is read.** The framework's refresher bumps the
  cache generation when the texts change; the generated warm-up ran once, at start, so from the first text edit on
  every `L["…"]` of a generated app answered its KEY until the app was restarted. Now a lookup the current generation
  cannot answer uses the culture's last warmed map (a few seconds stale, never a key), and `IsWarm(culture)` tells a
  warm-up service when to read again. Found by a browser test that read `App.Login.Sso.Button` on a button.

 — a generated app signs its users in with an organization account (both modes); doctor lists missing migrations

## [Tools 2.37.0] — 2026-12-17 — a generated app signs its users in with an organization account (both modes); doctor lists missing migrations

### Added
- **Single sign-on in every generated app** (Entra ID, ADFS / Active Directory, any OpenID Connect provider), off
  until the app's `Authentication:Mode` is `Sso` or `Both`. The sign-in page shows the provider's button; the Server
  keeps the sign-in's challenge (`SsoBrowserState`, Web 2.21.0) and establishes the session in one place
  (`AuthEndpoints.EstablishAsync`, used by the password sign-in too). **Commercial:** the Gateway relays
  `gateway/auth/methods`, `sso/start`, `sso/complete` to AppManagement (AsdamirVault_231/_232), which holds the
  settings and the secret. **Free:** the Gateway signs in through the provider itself (`OidcSignIn`, Core 2.13.0)
  and links users in its own `dbo.UserExternalLogins` (migration `V…__freemode_single_sign_on.sql`). In `Sso` mode
  a free app accepts a password only from a user with the Admin role. See `docs/cli.md` → *single sign-on*.
- **`asdamir app doctor` lists the migrations the current template ships and the app lacks**, compared by name
  (the stamp differs in every app). It never looked at migrations: an upgraded free app lacked the single sign-on
  migration and doctor said nothing.

### Measured
- The provider's return answers a short page that navigates on, not a redirect: the session cookie is
  `SameSite=Strict`, and with a plain redirect the browser arrived at the dashboard without it and was sent back to
  `/login` (browser test, mutation RED in both modes).

### Fixed
- **The generated warm-up reads the texts again whenever they change** (`Services/LocalizationWarmupService.cs`,
  framework-owned, with Web 2.21.1): before, a generated app showed raw keys on every page from the first text edit
  until it was restarted.
- **`gateway/auth/methods` is outside the sign-in limit.** The sign-in page asks it on every view, server-side —
  one address for all users — and counting it used up everyone's password attempts (the E2E suite turned 429).

### Upgrade (an app generated by Tools ≤ 2.36.1) — measured on an app generated by 2.36.1, both modes
1. Raise `Asdamir.Core` to `2.13.0` and `Asdamir.Web` to `2.21.1` in `Directory.Packages.props`.
2. Run `asdamir app doctor` and take what it lists: the framework-owned `src/<App>.Server/Auth/AuthEndpoints.cs` and
   `src/<App>.Server/Services/LocalizationWarmupService.cs` (replace), and in the Server's `Program.cs` the `SsoBrowserState` registration after the `AppUserSessionStore`
   line. **Free mode** also: the `sso` HTTP client and `OidcSignIn` registration after the `IJwtService` line of the
   Gateway's `Program.cs`, and the migration `V…__freemode_single_sign_on.sql` (copy it from a freshly generated app
   into `db/migrations`, then `asdamir db apply`).
3. From a freshly generated app take `Gateway/Controllers/AuthController.cs` (commercial: the three single sign-on
   actions and their two request records; free: those plus the `Sso`-mode check at the top of `Login`, the
   `KeyedRefusalAsync` helper and `Provider`), `Server/Components/Pages/Login.razor` (+ `.razor.css`), and in free
   mode `Gateway/Auth/FreeIdentityRepository.cs` (two methods; the interface gives them default bodies, so test
   doubles keep compiling). An untouched app replaces the files whole.
   **Commercial mode** also (added 2026-12-19; the note first shipped without it): put the seven
   `App.Login.Sso.*` texts — 21 rows, from the fresh app's `db/admin-onboarding/register_<app>.sql` — into a seed
   of your own (for example `db/admin-onboarding/localize_login_sso.sql`). AppManagement already serves them to
   every app, so the page shows them either way; without your own rows `asdamir audit localization` (which
   `run-tests.sh` runs) reports the seven keys as unseeded.
4. Build and run the app's tests; `asdamir app doctor` then reports nothing missing.
A commercial app that skips the upgrade keeps signing in with a password; its rows in AppManagement stay `Forms`.

## [Core 2.13.0 · Web 2.21.0] — 2026-12-17 — building blocks for single sign-on with OpenID Connect (Entra ID, ADFS / Active Directory)

### Added
- **Core 2.13.0 — `Asdamir.Core.Authentication.Sso`:** `OidcSignIn` (authorization code flow with PKCE: the
  provider's address for a sign-in, then the code exchanged and the id_token validated — signature, issuer,
  audience, lifetime, nonce), `SsoChallenge`, `SsoAuthorizeRequest`, `SsoIdentity`, `SsoException` with stable
  keys, `SsoSettings` (`Authentication:Sso:*`) and `SignInMode` / `SignInModes` (`Authentication:Mode` = `Forms`,
  `Sso` or `Both`; unknown or half-configured means `Forms`). A provider that rotated its keys is read again before
  the token is judged, at most every 30 seconds; when it cannot be read, its last keys stay in use. New dependency:
  `Microsoft.IdentityModel.Protocols.OpenIdConnect` (same version as the other IdentityModel packages).
- **Web 2.21.0 — `Asdamir.Web.Security.Sso.SsoBrowserState`:** keeps a sign-in's challenge in a protected,
  `HttpOnly`, `Secure`, `SameSite=Lax` cookie named after the application for ten minutes, and gives it back once,
  only for its own state; a return address outside the site is dropped.
- Nothing uses them yet: generated apps (both modes) wire them in the next releases. See
  `docs/fundamentals/authentication.md` → *Single sign-on*.

## [Web 2.20.2] — 2026-12-17 — a text, number or multi-line field used without `@bind-Value` no longer breaks the page

### Fixed
- **`AsdamirTextInput`, `AsdamirNumberInput` and `AsdamirTextArea` render without `@bind-Value`** — with `Value` and
  `ValueChanged`, or with a read-only `Value` alone. Blazor's `InputBase` refuses to render without a
  `ValueExpression` and the whole page stopped with "An error occurred, reload", although the components' own
  description said stand-alone use works. The edit dialog that `asdamir new page` generates for an entity with
  a Guid field shows it read-only in this way. The field now supplies an expression naming its own value when the
  caller gave none; a caller that binds keeps its own, so validation still names the model's field.
- **Upgrade:** raise `Asdamir.Web` to 2.20.2. Nothing else to change.

## [Web 2.20.1] — 2026-12-17 — a text field in a filter bar lines up with the selects beside it

### Fixed
- **An `AsdamirTextInput` in a filter toolbar (`.asd-toolbar`) is the size of the `AsdamirSelect` /
  `AsdamirDatePicker` beside it.** It kept its form size (a larger label, gap and padding), so its label stood
  higher than every other label in the bar. CSS only; no markup or API change.

## [Tools 2.36.1] — 2026-12-17 — a generated app's run-tests.sh runs the four audits; every audit takes a repeated --path

### Changed
- **A generated app's `run-tests.sh` runs `asdamir audit lint`, `localization`, `permissions` and `seeds`** from the
  app's root before the tests, and exits 1 when one of them fails — under a green test summary too. Until now it ran
  none, so a gate ran only when someone remembered: an app carried a pattern-based permission grant (AUD017) for
  months with every test run green. A machine without the tool, or a tool too old to know a gate (exit 64), is a
  loud **GATE SKIPPED** line, not a pass; `ASDAMIR_REQUIRE_AUDIT=1` makes it red (CI, before a release).
  `ASDAMIR=<path>` picks the tool. A freshly generated app passes all four, in both modes (a test runs them).
- **`audit lint` and `audit localization` take `--path` more than once**, like `audit permissions` and `audit seeds`.
  Before, a second `--path` printed usage (exit 64), so the four commands needed two different command lines. A file
  reachable from two paths is read once; with several paths, a finding's path keeps its root's name.

### Upgrade note
- `run-tests.sh` is a framework-owned file: `asdamir app doctor` lists it as different. Replace it with the
  generated one; if your copy runs extra steps, carry them over (the audit block sits right after the Python probe).
- **Correction to the Tools 2.23.1 note's reading:** the note asks for the two target tests, `TargetlessWrites` and
  `AuditUntargetedProbeController` — not the whole `AuditTrailTests.cs`. Those use only `new SmokeFactory()` and the
  endpoint table, so they fit an app whose test host is not the generated one (measured on two such apps); the
  rest of the file needs the generated `SmokeFactory`'s `AuditEntries`.

## [Core 2.12.0 · Tools 2.36.0] — 2026-12-17 — unauthenticated legacy ciphertext refused; a short salt is an error

### Changed (upgrade notes)
- **Core 2.12.0 — the legacy AES-CBC read path is closed by default.** `EncryptionService.Decrypt` refuses a value
  without the `v2:` prefix (it carries no integrity check) with an error naming the way out; set
  **`Security:AllowLegacyCiphertext=true`** to read such values again, run `asdamir secrets upgrade-legacy --apply`
  until it exits 0, then remove the setting. `CryptographyService` follows the same rule (new constructor
  `CryptographyService(key, allowLegacyCiphertext)`; the one-argument constructor refuses), and no longer returns a
  non-ciphertext input unchanged. **Who is affected:** only a deployment still holding values written before `v2:`
  existed — `asdamir secrets upgrade-legacy` (dry-run) says whether yours does.
- **Core 2.12.0 — `IsEncrypted` answers yes for the `v2:` prefix only** (while the legacy path is closed). Before,
  any base64 text longer than one block — an API key, a token — was called encrypted.
- **Core 2.12.0 — a `Security:EncryptionSalt` shorter than 16 characters stops the service at startup.** Before, it
  was ignored and the key derived as if no salt were set: **remove the setting to keep exactly that key**, or set
  one of at least 16 characters and rotate (`asdamir secrets rotate-key`).
- **Tools 2.36.0:** every `secrets` command refuses such a salt as a usage error (exit 64), before any connection is
  opened — the tool no longer accepts what the application stops on.

## [Tools 2.35.1] — 2026-12-16 — a generated CRUD page keeps a long value inside the window

- **Tools 2.35.1:** a page from `new page` / `new feature` marks its text and guid cells `cell-long` (the theme
  rule of Web 2.20.0, which new apps now pin): one long value with no space in it wraps instead of widening the
  table past the window. Numbers, dates, flags and the action cell are unchanged. The generated project rules
  (`CLAUDE.md`) say when a cell needs the class. **Existing pages:** add `class="cell-long"` to those `<td>`s by
  hand — `app doctor` does not compare `new page` output; it does list the `Asdamir.Web` pin (2.19.1 → 2.20.0),
  measured on apps generated by Tools 2.35.0 in both modes (`measure-upgrade.sh`). Proven: `APage_MarksItsTextAndGuidCellsCellLong_AndLeavesShortCellsAlone`
  and a `RowTemplate` case in `GridLongCellE2eTests` (three engines), each red under `mutate.py`.

## [Web 2.20.0] — 2026-12-15 — a long value no longer widens a table past the window

- The theme's `.asd-table td.cell-long` — a cell whose long value with no space in it (an e-mail, a key, a URL)
  breaks anywhere instead of widening the table, also inside `<code>`. Use it as
  `AsdamirGridColumn.CssClass = "cell-long"`. `AsdamirGridColumn.CssClass`'s doc now says what it does with a
  `RowTemplate`: it reaches only the header. Additive. Proven in a browser (Chromium, Firefox, WebKit).

## [Core 2.11.0 · Tools 2.35.0] — 2026-12-15 — agent-audit chain on SHA-512 (HashVersion 2)

### Added
- **Core 2.11.0:** canonicalization **HashVersion 2** — the agent-audit row hash and segment digest are SHA-512 with
  the full **64-byte** output (a quantum computer weakens collision resistance by output length; a truncated
  SHA-512 would gain nothing). `AgentActionCanonicalizerV2`; Archive Format v2 (`FormatVersion` 2 ⇔ `HashVersion`
  2); `AgentLedgerArchiveVerifier.Default` verifies v1 and v2. v1 is frozen and every existing row and archive
  verifies exactly as before. Specifications: `docs/fundamentals/agent-audit-canonicalization-v2.md`,
  `agent-audit-archive-format-v2.md`, golden vectors `agent-audit-golden-vectors-v2.json` (independent Python
  implementation).
- **Tools 2.35.0:** `asdamir audit verify-archive` reads Archive Format v2; `--expected-digest` takes 64 or 128 hex.

### Upgrading
- Archives exported after a ledger switched to v2 need Core 2.11.0 / Tools 2.35.0 to verify; an older verifier
  refuses a v2 archive (format error), it never misreads it.

## [Core 2.10.0 · Tools 2.34.0] — 2026-12-15 — the encryption key derived with PBKDF2-SHA512

### Changed
- **Core 2.10.0:** `EncryptionService` and `CryptographyService` encrypt a new value under a key derived with
  **PBKDF2-SHA512** (210 000 iterations). The `v2:` format and prefix are unchanged; a value written under the
  earlier PBKDF2-SHA256 key still decrypts (the SHA-512 key is tried first, the GCM tag refuses it, the SHA-256
  key is tried). Both keys are derived on first use, not at construction.
- **Tools 2.34.0:** the `secrets` commands read either; `--kdf sha256|sha512` chooses what they write (default
  `sha256`). `upgrade-legacy --kdf sha512` lists and rewrites the values still under the SHA-256 key.
- **Tools 2.34.0 — free-mode two-factor code digests on SHA-512:** HMAC-SHA512 (first 32 bytes) under an
  HKDF-SHA512 key, instead of HMAC/HKDF-SHA256. Same length, no schema change. A code issued in the minutes
  before the upgrade no longer verifies — the user asks for a new one.

### Upgrading
- **Order matters:** a reader older than Core 2.10.0 cannot open a value 2.10.0 writes — it fails (it does not
  take it for plaintext). Upgrade every process that reads the vault (the control plane; a free-mode app reads
  its own) before one that writes runs 2.10.0. Pass `--kdf sha512` to the CLI only after that.

## [Core 2.9.0 · Tools 2.33.0] — 2026-12-15 — password hashes on SHA-512

### Changed
- **Core 2.9.0:** `CryptographyService.HashPassword` writes **PBKDF2-HMAC-SHA512** (210 000 rounds, 16-byte salt;
  `$pbkdf2-sha512$…`). A SHA-256 hash (`$pbkdf2-sha256$…`, every hash written before) still verifies, and
  `NeedsRehash` now flags it. While both kinds exist each verification costs one derivation of each, so sign-in
  time does not reveal which kind an account holds or whether it exists.
- **Tools 2.33.0:** a free-mode app does the same (`User_RehashPassword`, which — unlike `User_ChangePassword` —
  leaves a due password change due). Generated apps pin Core 2.9.0. A starter password seeded by a register
  script stays SHA-256 on purpose (an older control plane must be able to verify it) and is rewritten at its
  first sign-in.

### Fixed
- **Tools 2.33.0 — free-mode Audit Trail page:** a long e-mail (Actor) or target was one unbreakable word that
  widened its column until the table ran past the window (measured +104 px at 1280 for a 77-character address).
  The two cells wrap now (`audit-wrap` in the page's CSS). This is the cause of the "+103 px, cause not found"
  E2E failure of 2026-12-09: it appeared only when another test's long e-mail happened to be in the trail.

### Upgrading
- An existing free-mode app (measured on an app generated by Tools 2.32.0: its 53 tests pass after these
  steps, and `asdamir app doctor` goes from "requires NeedsRehash(user.PasswordHash)" to nothing missing):
  1. a migration with the procedure — `CREATE OR ALTER PROCEDURE dbo.User_RehashPassword @userId INT,
     @newHash NVARCHAR(500) AS UPDATE dbo.Users SET PasswordHash = @newHash, UpdatedAt = SYSUTCDATETIME()
     WHERE Id = @userId;` (never `User_ChangePassword`: it also clears a due password change);
  2. `Task RehashPasswordAsync(int userId, string newHash, CancellationToken ct)` on `IFreeIdentityRepository`
     and its class (calls that procedure), and on the two test doubles in `PasswordPolicyTests` /
     `TwoFactorSignInTests` (`=> Task.CompletedTask`);
  3. in `AuthController`'s sign-in, after the password verified:
     `if (_crypto.NeedsRehash(user.PasswordHash)) await _identity.RehashPasswordAsync(user.Id, _crypto.HashPassword(req.Password), ct);`
  Without it nothing breaks: old hashes keep verifying, they are only not rewritten.

## [Tools 2.32.0] — 2026-12-15 — rotate-key covers queued secret pushes and names every unreadable value

### Fixed
- **`secrets rotate-key` left a queued secret push unreadable.** A secret setting's push waiting to be retried is
  stored encrypted (`FailedSyncOps.AppConfigBody`); the rotation did not include it, so once the new key was live
  that retry could not be read. It is re-encrypted with the rest now (a non-secret push is plain JSON and is
  left alone).
- **A refused rotation names every value neither key opens**, not just the first, so all of them can be fixed
  before the next attempt.

## [Tools 2.31.0] — 2026-12-15 — find and retire legacy (AES-CBC) secrets; two fixes in the secrets commands

### Added
- **`asdamir secrets upgrade-legacy`** — lists the at-rest secrets in AsdamirVault still in the legacy v1 form
  (AES-CBC, no integrity check) by name, never by value, and exits `1` while any remain; `--apply` rewrites them
  as `v2:` (AES-256-GCM) in one transaction. The legacy read path is to be removed in a future major version;
  this is how an installation learns it no longer needs it.

### Fixed
- **`secrets rotate-key` failed on every real vault.** The console's own registration row stores the marker
  `(self-managed)` instead of a client secret (every vault has it); the command read it as ciphertext no key
  could open and rolled the whole rotation back. The marker is now skipped. A setting in the legacy v1 form is
  carried to the new key instead of being reported as plaintext.
- **`secrets encrypt-plaintext` encrypted a legacy v1 value a second time**, as if it were plaintext — the
  reader then received the old ciphertext as its secret. It now names such a setting, leaves it alone and
  exits `1`, pointing to `upgrade-legacy`.

## [Core 2.8.0 · Tools 2.30.0] — 2026-12-15 — hybrid agent signatures (ECDSA P-256 + ML-DSA-65)

### Added
- **Core 2.8.0:** an agent key can be a **hybrid** of ECDSA P-256 and ML-DSA-65 (`ecdsa-p256+ml-dsa-65`): every
  record carries both signatures and is **valid only when both verify**, so it stays provable while either
  algorithm holds. `HybridAgentActionSigner` (`FromPrivateKeys`, `ExportPublicKey`),
  `HybridAgentActionSignatureVerifier`, `HybridAgentSignature` (the documented DER format), and
  `AgentActionSignatureVerifier` dispatches to it. Both halves sign under a domain label: a half cut out of a hybrid
  record does not verify as a single-algorithm record.
- **Tools 2.30.0:** `asdamir audit verify-signatures` verifies hybrid records.

### Where it can be verified
- Where ML-DSA is not available (macOS, OpenSSL 3.0) the classical half is still checked — a bad one is
  **Invalid** — and a good one is **not checked** (`KeyUnavailable`): half a hybrid signature is not a verified
  record. Format and the full table: `docs/fundamentals/agent-audit.md` → Algorithm.

## [Core 2.7.0 · Tools 2.29.0] — 2026-12-15 — post-quantum agent signatures (ML-DSA-65)

### Added
- **Core 2.7.0:** an agent can sign its actions with **ML-DSA-65** (FIPS 204), which a quantum computer does not
  break: `AgentSignatureAlgorithms.MlDsa65` (`ml-dsa-65`), `MlDsa65AgentActionSigner.FromPrivateSeed`,
  `MlDsa65AgentActionSignatureVerifier`, `MlDsa65PublicKey` (SPKI in the RFC 9881 form, 1974 bytes — fits the
  existing key column) and `AgentActionSignatureVerifier`, which verifies either algorithm by the name the record
  carries.
- **Tools 2.29.0:** `asdamir audit verify-signatures` does the same.

### Where it can be verified
- .NET 10 implements ML-DSA on OpenSSL 3.5 (Linux) or a current Windows. On macOS and on Ubuntu 24.04
  (OpenSSL 3.0) an ML-DSA record is reported **not checked** (`KeyUnavailable`), never invalid. Move an agent to
  ML-DSA when every host that verifies its records has the algorithm. Tamper evidence (the SHA-256 chain) is the
  same either way.

### Also
- `docs/fundamentals/encryption.md` → "Post-quantum posture": the measured list of primitives and what a quantum
  computer does to each.

## [Tools 2.28.0] — 2026-12-14 — mobile: an iOS head

### Added (`asdamir new mobile`)
- **`Platforms/iOS`**: the app delegate, a scene delegate, `Info.plist` and the keychain entitlement SecureStorage
  needs. Opt-in with `-p:IncludeIos=true` (on a Mac with Xcode and the `maui-ios` workload) — with iOS always in
  the target list, a Mac without the iOS workload could not even restore the app.
- The simulator build is signed ad hoc, so no Apple certificate is needed to run it there.
- `Info.plist` declares the UIKit scene lifecycle: apps built with the iOS 27 SDK must, or they crash at launch.
- Run once on an iPhone simulator (iOS 27.2): installs and the sign-in screen renders. Sign-in, the drawer and
  sign-out are measured on Android only.

### Upgrade note
- An existing mobile app that wants iOS copies `Platforms/iOS` from a new app and the `IncludeIos`,
  `SupportedOSPlatformVersion` (ios), `CodesignEntitlements` and simulator `CodesignKey` lines of the new
  `<Name>.Mobile.csproj`. Nothing changes for Android.

## [Tools 2.27.1] — 2026-12-14 — mobile: the dark theme reaches the system bars

### Fixed (`asdamir new mobile`)
- In the dark theme the strips above and below the page stayed light. `MainPage` now follows the app's theme:
  the strips take the dark page colour, and on Android the status-bar and navigation-bar icons turn light so
  the clock and the battery stay readable.

### Upgrade note
- An existing mobile app takes `MainPage.xaml.cs` from a new app.

## [Tools 2.27.0] — 2026-12-14 — mobile: the screens' texts are kept centrally

### Changed (`asdamir new mobile`)
- **The 36 texts of the app's own screens** (sign-in, two-step code, forgotten password, password change,
  drawer) were compiled into the app: changing a word meant rebuilding and reinstalling it on every phone.
  They are now `Mobile.<key>` texts the app asks its Gateway for — also before sign-in — with the compiled copy
  used only when the Gateway has not answered, so the sign-in screen still speaks the user's language offline.
- Seeded for every managed app at once (the global scope) and in a free-mode app's own seed. An app that
  wants different wording sets the key for itself.
- New generated tests: `UiStateTests` (the Gateway's wording wins for its culture; blank and other-culture
  answers do not; the same answer twice redraws once).

### Fixed (`asdamir new app --mode free`, found before release)
- Appending these texts to the free-mode seed made one `INSERT … VALUES` statement exceed SQL Server's 1000
  rows, and the migration failed. They are a statement of their own; a test now counts the rows of every such
  statement in the templates and migrations.

### Upgrade note
- An existing mobile app: take `Services/UiState.cs`, `Layout/MainLayout.razor` and
  `tests/…/UiStateTests.cs` from a new app (`asdamir app doctor` lists the missing test file). A free-mode
  Gateway needs the `Mobile.*` rows: copy the second `INSERT INTO @Seed` block of a new app's
  `freemode_management_seed` migration into a new migration of its own.

## [Tools 2.26.0] — 2026-12-14 — `app doctor` reads a mobile app

### Added
- **`asdamir app doctor` on an app from `asdamir new mobile`.** Until now doctor knew web apps only, so a fix
  made in a mobile template reached an existing mobile app through nothing but a changelog line. It generates
  a reference mobile app and reports: silenced security advisories the current template no longer silences,
  every package pin the app lacks or holds lower (not only `Asdamir.*`), a missing or changed service
  (`MobileAuthService`, `MobileApiClient`, `MobileLocalizationService`, `MobileMenu`, `ITokenStore`), a
  missing generated test file, and a missing `CLAUDE.md`. Same exit codes and accepted-findings file.
- Measured on a mobile app generated by Tools 2.25.0: the silenced SQLite advisory and the five SQLitePCLRaw
  pins of 2.25.1 — exactly what an existing app has to change.

## [Tools 2.25.1] — 2026-12-14 — mobile: the offline cache's SQLite is patched (CVE-2025-6965)

### Security
- **A new mobile app restored `SQLitePCLRaw.lib.e_sqlite3` 2.1.11**, affected by CVE-2025-6965 (high). It
  was a recorded risk acceptance from June, with the NuGet audit warning suppressed until "a fixed
  e_sqlite3 ships"; 2.1.12 shipped, and the suppression kept the build quiet. The template now pins the
  SQLitePCLRaw packages (native Android and iOS included) to 2.1.14 and no longer suppresses the advisory.

### Upgrade note
- An existing mobile app: in `Directory.Packages.props` set `SQLitePCLRaw.lib.e_sqlite3`,
  `SQLitePCLRaw.lib.e_sqlite3.android`, `SQLitePCLRaw.lib.e_sqlite3.ios`, `SQLitePCLRaw.provider.e_sqlite3`
  and `SQLitePCLRaw.core` to `2.1.14`, and delete the `NuGetAuditSuppress` item for
  `GHSA-2m69-gcr7-jv3q`.

## [Tools 2.25.0] — 2026-12-13 — mobile: tests for the API client; the app's own project rules

### Added (`asdamir new mobile`)
- **`ApiClientTests`** — eleven generated tests of `MobileApiClient` against a stand-in Gateway that checks
  the token it is sent: the token on every call; a refused token renewed once and the call repeated; the
  sign-out when renewal is refused too; five calls refused at once renewing once; no connection answers
  nothing and signs nobody out; the saved copy shown when the connection is gone (with a control: nothing
  saved, nothing shown). 53 generated tests in all.
- **`CLAUDE.md` and `.claude/memory/README.md`** for the mobile app: which service owns calls, tokens,
  sign-in and the drawer; text never in markup; offline as a state; a screen looked at on an emulator before
  it is called done. A test of the generator checks that every identifier the file names exists in the app.

### Upgrade note
- An existing mobile app copies `tests/…/ApiClientTests.cs` from a new app, and `CLAUDE.md` if it wants the
  rules. No source file of the app changes.

## [Tools 2.24.0] — 2026-12-13 — mobile: the drawer in the screen's language, and only pages the app has

### Fixed (`asdamir new mobile`)
- **The drawer showed the menu's stored names** ("Dashboard", "Audit Trail") whatever the screen's language.
  Each item is now labelled with the text the web navigation uses for the same address (`Menu.<Slug>`;
  `App.Nav.Dashboard` for `/`), falling back to the stored name; changing the language changes the labels.
- **The drawer listed pages the mobile app does not have.** The Gateway's menu is the web app's; an item with
  no page in the app (the web app's Audit Trail) opened "this page was not found". Only items the app has a
  `@page` for are listed.
- A failed load of the texts was cached as "no texts" for the life of the app; it is no longer cached.
- The menu button's label is in the screen's language.

### Added
- `Services/MobileMenu.cs` and its tests (42 generated tests in all).

### Upgrade note
- An existing mobile app: take `Services/MobileMenu.cs` and its test file from a new app, and the
  `MainLayout.razor` lines that use it (`MobileMenu.Label`, `MobileMenu.HasPage`, the `Loc` inject).

## [Tools 2.23.2] — 2026-12-13 — new apps pin Asdamir.Data 2.9.2

### Changed
- A generated app pins **Asdamir.Data 2.9.2** (the audit forwarder no longer fails a host's shutdown when it
  was disposed before being stopped). An existing commercial app raises the pin in `Directory.Packages.props`.

## [Tools 2.23.1 · Data 2.9.2] — 2026-12-13 — a test lists the writes that would be recorded without a target

### Fixed (Data 2.9.2)
- **`CentralAuditForwarder.StopAsync` threw `ObjectDisposedException` when the host had disposed the forwarder
  before stopping it.** A commercial app's test host torn down early reached a disposed token source and the
  whole shutdown failed — an intermittent red in a generated app's own tests. A stop after a dispose now ends
  quietly, and entries still queued are written to the log like any other undelivered entry.

### Added
- **`Every_audited_write_endpoint_whose_route_carries_a_value_names_its_target`** in the generated
  `AuditTrailTests`. An endpoint whose route carries its record under a name the trail does not read
  (`periods/{periodId}/close` without `TargetRoute`) was recorded with an empty target, and nothing said so.
  The test reads the endpoint table and lists such endpoints, and a `TargetRoute` the route does not have.
  Its twin proves the check can fail on a test-only endpoint.

### Upgrade note
- An existing app copies the two tests, the `TargetlessWrites` helper and `AuditUntargetedProbeController`
  from a freshly generated `AuditTrailTests.cs` (every type is written in full). Expect it to list endpoints
  on first run: each needs `TargetRoute = "<route value>"` on its `[AuditAction]`.

## [Tools 2.23.0] — 2026-12-13 — a read a caller may not make is in the audit trail

### Added
- **A read answered `403` is recorded.** Until now only state-changing requests left an entry, so a signed-in
  user working through addresses they have no right to read left no trace. The refusal middleware now
  records a `GET` answered `403` — caller, endpoint, target — once per caller, endpoint and target in ten
  minutes (a list that reloads would otherwise write an entry per request).
  `Audit:RecordRefusedReads = false` switches it off.
- Not recorded, by decision: a read answered `401` (nobody to name; an expired session would write one per
  page element) and successful reads.

### Upgrade note
- An existing app: `asdamir app doctor` lists `Audit/Audit.cs` as different; replace it. No `Program.cs`
  change. The trail starts to receive refused reads from that moment; nothing stored is renamed.

## [Tools 2.22.0] — 2026-12-13 — a session has a maximum lifetime

### Added
- **`Session:MaxLifetimeHours`.** A session that kept renewing never ended: each renewal issued a refresh
  token with a new expiry. A session now carries the moment of its sign-in, every renewal hands it on, and a
  renewal is refused once the session is older than the limit — the user signs in again. Defaults: the
  a managed app **720** hours (30 days), a free-mode app **720**; `0` = no limit. A refresh
  token never expires later than its session ends. Reaching the limit revokes nothing else of the user.
- Commercial apps need no change: the control plane applies the app's own row. New apps are registered with
  the row.

### Upgrade note
- **An existing free-mode app** has no limit until it is upgraded: add a migration with the
  `RefreshToken_Create` / `RefreshToken_ValidateAndRotate` statements and the `ALTER TABLE` above them from a
  freshly generated `FreeModeManagementProcs` migration, take `IdentityRepository.cs` from a new app and the
  `Refresh` / `IssueAsync` / `MaxSessionLifetime` members of `AuthController.cs` (`asdamir app doctor` lists
  the controller), and add the settings row. The two fake repositories in the app's Gateway tests gain one
  member (`RotateRefreshAsync`).

## [Tools 2.21.0] — 2026-12-13 — sign-out ends the session on the server

### Fixed
- **A generated app's sign-out only forgot the tokens on its own side.** The web app removed its server-side
  session and the mobile app emptied the device; the refresh token stayed valid where it was issued, so a copy
  of it went on renewing until it expired. Sign-out now posts the refresh token to `gateway/auth/logout`,
  which spends it — in the app's own database (free mode) or on the control plane (commercial,
  `api/admin/auth/app-logout`). No new token is issued; the answer is always 204; only a token of this app is
  accepted. A Gateway that cannot be reached never blocks a sign-out.
- The audit trail records it as `auth.logout`.

### Upgrade note
- **Commercial apps need the control plane updated first** (the `app-logout` endpoint). Against an older
  control plane the Gateway's call is answered 404 and the sign-out stays local, as before.
- An existing app: `asdamir app doctor` lists `Auth/AppUserSessionStore.cs` and `Auth/AuthEndpoints.cs` as
  different (replace them) and the Gateway's `AuthController` as missing the `Logout` action (copy it from a
  freshly generated app). A mobile app: copy `LogoutAsync` from a new `MobileAuthService.cs`.

## [Tools 2.20.1] — 2026-12-13 — the mobile app, run on an emulator: three defects only a screen shows

### Fixed (`asdamir new mobile`)
- **The page drew under the system bars.** On Android 15+ an app is edge to edge: the app bar sat under the
  clock and the sign-out button under the gesture handle. `MainPage.xaml` sets `SafeAreaEdges="All"`, and the
  two strips take the page's background instead of a blue that belongs to no part of the app.
- The logo on the login, forgot-password and drawer was a fixed letter "G" for every app; it is the app's own
  initial.
- The closed drawer's shadow showed as a grey band down the left edge of every screen.

### Measured
- The generated app was installed on an emulator (Android 15, arm64) and used against a free-mode Gateway
  generated the same hour: sign-in refused and accepted, the dashboard and menu read from the Gateway, the
  password policy's refusal shown in Turkish. The three defects above were found by reading the screenshots.
  No test repeats that run.

### Upgrade note
- An existing mobile app: add `SafeAreaEdges="All"` and `BackgroundColor="{StaticResource PageBackground}"` to
  `MainPage.xaml`, the `PageBackground` colour to `App.xaml`, and move the drawer's `box-shadow` to
  `.drawer.open` in `wwwroot/css/app.css`.

## [Tools 2.20.0] — 2026-12-13 — the mobile app: two-step sign-in, password change, tests, and a build that is checked

### Fixed (`asdamir new mobile`)
- **An account with two-step sign-in could not sign in on mobile.** The Gateway answers such an account with a
  token for the second step and no session tokens; the app read "no tokens" as "wrong password". The login
  card now asks for the code and completes the sign-in at `gateway/auth/twofactor/verify`.
- **Every failed sign-in was "invalid username or password"** — also too many attempts (`429`), a server error
  and no network. They are five outcomes now, each with its own sentence; an unexpected error showed the
  Turkish literal `Hata: <type>` in every language.
- `MobileAuthService.sbn` carried a literal date in its header instead of the generation time.

### Added
- **Change password** screen (`/change-password`, in the drawer): the Gateway applies the app's password policy
  and its refusal is shown in its own words, in the screen's language; a change ends every session and the
  app returns to login.
- **19 generated tests** of the auth service against a stand-in Gateway (`AuthServiceTests`): each sign-in
  outcome, the two steps, single renewal for several rejected calls, the password change (who it is sent as,
  in which language, what ends). The generated suite was three token-store tests.
- **The framework builds what it generates.** A scaffold test runs the generated mobile tests and builds the
  Android head (`net10.0-android`, `android-arm64`) where the `maui-android` workload is installed — and skips
  loudly where it is not. Until now no suite built the head.

### Not changed, and said
- Sign-out is local: the Gateway has no sign-out call, so the refresh token is not revoked on the server.
- The login-side texts are compiled into the app, not read from the app's localization.
- Nothing runs the app on a device or an emulator.

### Upgrade note
- An existing mobile app: take `Services/MobileAuthService.cs`, `Pages/Login.razor`, `Pages/ChangePassword.razor`
  and the new keys of `Services/UiState.cs` from a freshly generated app; `LoginAsync` now returns a
  `SignInResult` instead of `bool` (a caller of the old signature does not compile — on purpose). `asdamir
  app doctor` does not cover a mobile app.

## [Tools 2.19.2] — 2026-12-12 — doctor sees the two generated files Tools 2.13.4 changed

### Fixed
- **`asdamir app doctor` could not see two changes of Tools 2.13.4**, because they are in generated files an app
  may edit, which doctor does not compare whole: the Gateway `AuthController`'s `ChangePasswordRequest` lost
  `[MinLength(8)]` on the new password (an attribute answers first, with a fixed 8 and an English 400, before
  the app's password policy is asked), and the change-password page sends the user's language. An app
  generated before 2.13.4 passed doctor with both old lines. Both are marked values now
  (`// asdamir:doctor require`), reported under MISSING SECURITY VALUES, in both modes.
- `docs/cli.md` says what was true and unwritten: the comment lines at the very top of a framework-owned file
  are not compared.
- Only two template comment markers changed; a generated app behaves as with 2.19.1.

### Measured
- On a real app's two pre-2.13.4 files doctor lists both and exits 1; on the same app after its upgrade, and on
  another upgraded app, it lists nothing new.

## [Tools 2.19.1] — 2026-12-12 — a generated app pins Asdamir.Web 2.19.1

### Changed
- `asdamir new app` pins **Asdamir.Web 2.19.1** (`AsdamirFileUpload` takes its HTTP client at the moment of
  sending — below). No template changed; an existing app raises the `Asdamir.Web` version in its
  `Directory.Packages.props`.

## [Web 2.19.1] — 2026-12-12 — `AsdamirFileUpload` takes its HTTP client when it sends, not when the page renders

### Fixed
- **`AsdamirFileUpload` could not be used with a generated app's own authorization.** A generated page reads
  the access token from the session just before every call (`AuthedApiAsync`), because a token copied once is
  an expired token an hour later. The component took a fixed `HttpClient` (or a factory name, whose handlers
  cannot reach the session): a file sent from a page that had stayed open carried the token of the moment the
  page rendered, the API answered 401 and the session ended. New: **`ClientFactory`** — asked for the client at
  the moment of sending, every time (`ClientFactory="AuthedApiAsync"`), winning over `Client` /
  `HttpClientName`; and **`OnSending`** — the request, just before it leaves, for a header that must be current
  (`Accept-Language`). A failure of either is reported like a request that got no answer. Reported by Recon
  before it moved a page to the component; 2.19.0 was released without trying the component in a page written
  the way the generator writes pages.
- **`Clear()`** on the component: the page empties the picker after an answer that is not a success and still
  ends the upload (a `409` "uploaded before"). `ClearOnSuccess` looks at the status code only.

### Tests
- Five unit tests (a token renewed between two sends is the one sent; the hook runs once per send; a failing
  factory or hook sends nothing and keeps the file; `Clear()`), four mutations red. The browser tests now run
  on a page that takes its client per call, as a generated page does.

### Upgrade note
- A page already on 2.19.0 with `Client="…"`: if that client carries a per-session token, switch to
  `ClientFactory`. Nothing else changes; no parameter was removed.

## [Tools 2.19.0] — 2026-12-12 — a generated app gets `AsdamirFileUpload`

**Publish after Asdamir.Web 2.19.0 is on nuget.org and recorded** — the template names a component of that
version.

### Changed
- `asdamir new app` pins **Asdamir.Web 2.19.0**. A free-mode app seeds the upload component's two texts
  (`FileUpload.Upload`, `FileUpload.Failed`, tr / en / ru) into its own database; a commercial app inherits
  them from the control plane. The generated project rules name `AsdamirFileUpload`.
- An existing app: raise the `Asdamir.Web` pin; a free-mode app adds the six rows from a freshly generated
  `FreeModeManagementSeed` (without them the button and the message are English).

## [Web 2.19.0] — 2026-12-12 — `AsdamirFileUpload`: chooses a file and sends it

### Added
- **`AsdamirFileUpload`** — the picker plus the upload a page used to write by hand: the selected file and
  when it is gone, the busy state, the multipart request (streamed, never held in memory), emptying the
  picker after an accepted upload and keeping the file after a refused one, removing its message when another
  file is chosen. The page keeps one thing: the answer is handed to `OnResponse` while it is open, and what
  it means is the page's to say. `MaxFileSize` is required and is one number for the picker's check and the
  stream that is sent. Proposed by Recon, whose second upload page had left three of those steps out.
  See `docs/ui-components.md`.
- `AsdamirFilePicker`'s invisible file input has an accessible name (the zone's title) and no browser tooltip
  ("No file chosen", in the browser's language).

### Tests
- **Seven browser tests** (`FileUploadE2eTests`, the first for either component): the API receives the bytes
  the test made (5 MB, compared by hash) with the page's other fields; a refused upload keeps the file; a
  page requirement and an oversized file send nothing (read from the API's own request counter); a refused
  second choice leaves nothing to send; auto-upload; the invisible input covers the zone, has a name and is
  reachable by keyboard. Ten unit tests through the real input; nine mutations red.
- The browser run found a defect in the first design: after an accepted upload the component told the page
  "selection changed", and a page that clears its result on that event erased the success it had just shown.

## [Tools 2.18.3] — 2026-12-12 — a generated app pins Asdamir.Web 2.18.1

### Changed
- `asdamir new app` pins **Asdamir.Web 2.18.1** (the `AsdamirFilePicker` fix below). No template changed; an
  existing app raises the `Asdamir.Web` version in its `Directory.Packages.props` (`asdamir app doctor` lists
  the pin as behind).

## [Web 2.18.1] — 2026-12-12 — a refused second choice in `AsdamirFilePicker` tells the page the first file is gone

### Fixed
- **`AsdamirFilePicker` dropped a selected file without telling the page.** With a file selected, choosing a
  second one that the picker refuses (larger than `MaxFileSize`, or not matching `Accept`) removed the first
  file's card and showed the error — and raised nothing. A page keeps the file it got from `OnFileSelected`
  until `OnCleared`; so the page still held the first file, and its upload button sent a file the user no
  longer saw and had just tried to replace. `OnCleared` is now raised in that case (the earlier file also
  cannot be read any more: the native input is recreated). A refused choice with no file selected still raises
  nothing; a second ACCEPTED choice still raises only `OnFileSelected`. Reported by Recon, measured through
  the real `InputFile`.
- Four tests through the real `InputFile` (too large, wrong type, nothing selected, accepted → accepted),
  proven red by two mutations. `docs/ui-components.md` now says when each event is raised, and that a file
  must be read before `Clear()`.

### Upgrade note
- A page that listens to `OnCleared` needs no change and is now protected. **A page that does not listen to
  `OnCleared` is not protected by this fix** — it keeps a removed file whatever the picker does; add the
  handler and drop the file there.
- No public type or parameter changed.

## [Tools 2.18.2] — 2026-12-12 — doctor reports validators that are never registered

### Fixed
- **`asdamir app doctor` did not report a Gateway whose validators never run.** The generated Gateway
  registers every `IValidator<>` of its assembly with a `foreach`. An app generated before that scan existed
  has none: its `<Name>DtoValidator` classes compile, its controllers receive an empty validator set, every
  test passes, and no request is ever validated by them. Doctor compares `Program.cs` by its calls, a `foreach`
  is not a call, and the scan's lines were printed under "NOT CHECKED" — which is never a failure. Found
  upgrading a real app that had run without its two validators for months.
  Doctor now lists it under MISSING WIRING ("validators registered …") and exits 1. It is reported only for a
  Gateway that has a validator class or injects `IValidator<…>` (an app with no validators is asked for
  nothing), and FluentValidation's own `AddValidatorsFromAssembly…` counts as the same wiring.
- No template changed; a generated app is the same as 2.18.1.

### Upgrade note
- **Run `asdamir app doctor` on every app generated before the validator scan existed** (it lists the scan if
  the app lacks it). Adding the scan turns the validators ON: requests they refuse were accepted until now.
  Read what each validator requires before deploying, and run the app's tests with the scan in place.
- Measured: on the affected app's old `Program.cs` doctor lists the finding and exits 1; on the same app after
  its upgrade, and on an app with no validators, it lists nothing.

## [Tools 2.18.1] — 2026-12-12 — the shared-name check can be copied into an older app as it is

### Fixed
- The 2.18.0 upgrade note told an existing app to copy `No_two_write_endpoints_of_this_app_share_an_audit_action_name`,
  its twin and `SharedActionNames` from a new app's `AuditTrailTests.cs`. Measured on an app generated by Tools
  2.17.0, that did not work twice over: the three members used two `using` lines an older test file does not
  have, and the twin (`The_shared_name_check_sees_two_endpoints_under_one_name`) asserted that the test probes
  share exactly ONE name — true under the `Method` rule, false under the `Verb` rule an existing app is on. The
  members now write every type in full and the twin asserts the one name that is shared under either rule. A
  failure of the check lists every shared name, not the first.
- Only the generated test file changed; a generated app's own code is the same as 2.18.0.

### Measured (the 2.18.0 upgrade note, on an app generated by 2.17.0)
- `asdamir app doctor` lists `src/<App>.Gateway/Audit/Audit.cs` as differing and nothing else.
- With only that file replaced: the app's own 37 Gateway tests pass, so no action name changed and `Program.cs`
  needs no edit.
- With the three members copied in: they compile and pass on the `Verb` rule.

## [Tools 2.18.0] — 2026-12-12 — a write refused for an invalid body is audited; unnamed endpoints are named by their action

### Fixed
- **A write rejected by automatic validation left no audit entry.** `[ApiController]` answers a body that fails
  validation with `400` from its own filter, which runs before the action and before every other action
  filter — so the generated audit filter never ran, and the refusal middleware records only 401 / 403 / 429.
  A `400` the action itself returned was recorded; the automatic one was not, in every generated app.
  `AuditActionFilter` (`src/<App>.Gateway/Audit/Audit.cs`) is now also a result filter that always runs: a
  state-changing request answered by an earlier filter is recorded when that answer is written — once, as a
  failure, under the endpoint's own action name and target (`TargetRoute` included). The reason names the
  refused fields (at most ten, plain member paths) and never a validation message or a submitted value: the
  framework's own message quotes what was sent. The same path records a write any other filter answers first
  (`415`). Reads are not recorded. `docs/fundamentals/audit-logging.md` described the missing entry as
  deliberate; that sentence is replaced.

### Changed
- **An endpoint without `[AuditAction]` is named by its action method in a NEW app**: `<controller>.<action
  method>`, lower case, words separated by a hyphen, a trailing `Async` dropped — `ClosePeriod` on
  `ReportingController` is `reporting.close-period`. The old name, `<controller>.<http verb>`, put every
  same-verb write action of a controller under one name (approving and rejecting a proposal were both
  `proposals.post`) and nothing failed. The rule is chosen by `Audit:DefaultActionName` in the Gateway's
  `appsettings.json`: `Method` (what `new app` now writes) or `Verb` (also what an absent or unknown value
  means). The action filter and the refusal middleware build the name through one rule
  (`AuditRequest.ActionName`), so a refused request is named as its action would have been.

### Added
- Eight generated tests in `AuditTrailTests` (both modes): an invalid body is recorded once with the right
  name and target and without the submitted value; a valid body once as a success; an action's own `400`
  once; an invalid read not at all; two write actions of one controller under two names; the `Verb` rule
  keeps the old names; **no two audited write endpoints of the app share an action name** (read from the
  endpoint table — two overloads of one method name still collide), with a test proving that check can fail.

### Upgrade note
- An existing app: replace `src/<App>.Gateway/Audit/Audit.cs` with the one a 2.18.0 app gets (`asdamir app
  doctor` lists it as differing). No `Program.cs` change is needed. **Its action names do not change**: without
  `Audit:DefaultActionName` the app stays on `<controller>.<verb>`. Setting it to `Method` is your decision —
  entries written from then on carry the new names, stored entries keep the old ones, and a report filtered
  by an old name stops finding new entries. Endpoints with `[AuditAction("…")]` are unaffected either way.
- From that file on, a write refused with an automatic `400` appears in the trail as a failure. A test that
  asserts "no entry" for such a request goes red on purpose.
- To get the shared-name check, copy `No_two_write_endpoints_of_this_app_share_an_audit_action_name`, its
  twin and `SharedActionNames` from a 2.18.0 app's `tests/<App>.Gateway.Tests/AuditTrailTests.cs`. On the
  `Verb` rule it lists every controller with two same-verb write actions that do not name themselves.

## [Tools 2.17.0] — 2026-12-12 — an audited endpoint can name which route value is its target

### Added
- **`[AuditAction(…, TargetRoute = "periodId")]`** in a generated Gateway's `Audit/Audit.cs`. The audit entry's
  target was read from the route values `id`, `code` or `key` only, so an endpoint whose route names its target
  differently (`periods/{periodId}/close`, `runs/{runId}/items/{itemId}`) was recorded with an empty target.
  With `TargetRoute` the target is that route value — also when the request is refused before the action runs
  (401 / 403), because the action filter and the refusal middleware now read the target through one rule. An
  endpoint that names none behaves as before. A name the route does not have leaves the target empty and does
  not affect the request.
- Four generated tests in `AuditTrailTests` (both modes), on a route with two values: the named value is
  recorded on success and on refusal, an endpoint naming none still reads `id`, a misspelt name records no
  target.
- The generated `CLAUDE.md` tells an app to name the target of such an endpoint.

### Upgrade note
- An existing app: replace `src/<App>.Gateway/Audit/Audit.cs` with the one a 2.17.0 app gets (`asdamir app
  doctor` lists it as differing), then add `TargetRoute` to every write endpoint whose route has no `id`,
  `code` or `key`. Nothing finds those endpoints for you: list the app's `[HttpPost]` / `[HttpPut]` /
  `[HttpPatch]` / `[HttpDelete]` routes and read them. Entries already stored keep their empty target.

## [Tools 2.16.0] — 2026-12-11 — a generated app starts with its project rules and a memory folder

### Added
- **`asdamir new app` writes `CLAUDE.md` and `.claude/memory/README.md`** (both modes). `CLAUDE.md` gives Claude
  Code and every developer the app's two tiers, its commands and the rules an Asdamir app follows: layered
  architecture, where management data lives in this mode, Asdamir components before hand-written markup, CSS
  isolation (no inline `style=`), the linked theme, localized text in three cultures, idempotent and immutable
  migrations, secrets, endpoint policies, tests through the real pipeline, "no workaround — write the framework
  gap down", and a session note in `.claude/memory/` at the end of every work session. The file is the app's
  own afterwards; its last section is for the product's domain rules.
- **`asdamir app doctor` reports an app without a `CLAUDE.md`** ("NO PROJECT RULES"). Only the file's absence
  is reported — its content is never compared. An app that keeps its rules elsewhere accepts the line in
  `.asdamir/doctor-accepted.txt` with the reason.
- The generated `.gitignore` excludes `.claude/settings.local.json` (a machine's own settings); the rules file
  and the notes are committed.

### Why
The first consumer app was generated without these rules and relearned them one defect at a time — inline
styles, hand-written tables, literal text, no session notes — until it wrote its own file months in.

### Upgrade note
Nothing changes in a running app. To add the file to an existing app, see `docs/cli.md` →
"A generated app starts with its rules written down".

## [Tools 2.15.0] — 2026-12-11 — the general request limit counts a signed-in user as that user

- **The general limit** (`RateLimiting:Global:*`, off unless `Enabled`) counted every request by the client's
  ADDRESS: it ran in `UseRateLimiter()`, before `UseAuthentication()`, where no user is known yet. An office
  behind one NAT or VPN address was one count — 30 people opening a page every 10 seconds is about 1,080
  requests a minute against the default 600 — and raising the limit only let one client spend the whole
  office's share. It now runs as its own middleware right after `UseAuthentication()` and counts a request
  with a token the Gateway validated by tenant + subject, anything else by address. A token with a wrong
  signature or an expired one counts as no token (by address), so a made-up token cannot open a fresh count.
  The sign-in limit (`"auth"`) stays where it was, before authentication. Measured and asked for by Recon
  (2026-12-06; the note had not reached us — the 2026-12-11 reminder did).
- **Generated tests:** `Two_users_behind_one_address_are_counted_separately`,
  `A_token_the_gateway_does_not_accept_is_counted_by_address` (both modes); the existing ones still pin the
  anonymous count and the health probe.
- **`asdamir app doctor`** (2.15.0) lists a Gateway with an older limit block ("request limits per signed-in user") and
  requires the marked `ctx.User.Identity?.IsAuthenticated == true`.
- **Existing apps:** see `docs/cli.md` → "The general request limit" for the four pieces to copy.

## [Web 2.18.0 · Tools 2.14.3] — 2026-12-11 — the error boundary and the security components speak the user's language; the grid names the Excel limit

- **Web 2.18.0 — the error boundary and the security components.** `AsdamirErrorBoundary`, `AuthorizeView`,
  `AuthenticationGuard`, `AccessDenied` and `RedirectToLogin` showed Turkish (or English) words to every app,
  and `AccessDeniedInfo` English ones with English parameter defaults. All resolve through `IComponentLocalizer`
  now (`ErrorBoundary.*`, `Component.AccessDenied` / `.SignIn` / `.SignInRequired` / `.GoHome` / `.GoBack` / …,
  `AccessDeniedInfo.*`), English when the host has no localizer or no row. `AccessDeniedInfo.Title` and
  `Subtitle` default to `null` = the localized text (a value the page passes still wins); its lockout line
  gives the wait as `h:mm:ss`, readable in every language. `AuthorizeView` tells a SIGNED-OUT user to sign in;
  it used to say "you have no permission". `AccessDeniedInfo`'s stylesheet, which also sat in its markup as
  text, is only in its `.razor.css` now.
- **Web 2.18.0 — the grid names the Excel limit.** When the export provider throws
  `GridExportTooLargeException(maxRows)`, the message says "more than 50,000 rows" (`Grid.Export.TooLargeRows`);
  without a limit it names no number, as before. A NEW key, so an app on an older Asdamir.Web never shows a raw
  `{0}`. Asked for by Recon.
- **Tools 2.14.3** — `asdamir new app` pins Asdamir.Web 2.18.0, and a free-mode app's seed carries the new keys
  in three languages. A free-mode app generated earlier shows English for them until it adds the rows (copy the
  `-- Security and error components` block of a freshly generated app's management seed).
- **Tools 2.14.3 — the generated inactivity dialog** catches `JSDisconnectedException` when it starts its idle
  script: a user who left the page while it read its settings was logged as "Unhandled exception in circuit".
  An app generated earlier adds the `try`/`catch` around `asdIdle.start` by hand (`Components/Layout/SessionTimeout.razor`).

## [Tools 2.14.2] — 2026-12-10 — generated apps pin Asdamir.Web 2.17.0

- `asdamir new app` pins `Asdamir.Web` 2.17.0 (below). No template change; an existing app raises its own
  `Asdamir.Web` `PackageVersion` to get `ReloadFromFirstPageAsync()`.

## [Web 2.17.0] — 2026-12-10 — a server-mode grid goes back to the first page after a filter

- **`AsdamirGrid.ReloadFromFirstPageAsync()`.** A page that filters a server-mode grid with its own controls (a
  status, a date range) called `ReloadAsync()`, which reads the CURRENT page again — so on page 2 a new filter
  asked the API for its second page and the user did not see the result's first rows (measured by Recon:
  `offset=25&fetch=25&status=Failed`). The new method resets the page and keeps the search and sort; in
  in-memory mode it shows the first page. `ReloadAsync()` is unchanged — it is for a saved or deleted row.
- **A failed read says so once.** The footer showed "No records" beside "The list could not be loaded."; it is
  now empty then. The test that was meant to pin this looked for the table's "No records." with a full stop and
  could not see the footer's text without one.
- **Docs:** the `Grid.*` keys an app does NOT have to seed, and where they come from (the control plane's global
  rows for a commercial app; the app's own seed for a free-mode app).

## [Tools 2.14.1] — 2026-12-10 — `app doctor` sees a value that changed inside a call

- **MISSING SECURITY VALUES.** doctor compared `Program.cs` by the NAMES of its calls, so a value that changed
  inside a call that is still there was invisible: with the Server's `frame-ancestors 'none'` back at `'self'`,
  or `AddInteractiveServerRenderMode()` without its setting, it said "Nothing is missing" (measured by Recon,
  the third such case). A template now marks such a value with `// asdamir:doctor require "…"` beside its line;
  doctor requires that fragment in the app's same file (whitespace-insensitive; a value left only in a comment
  does not count). Marked today: the Server's `frame-ancestors 'none'` and `ContentSecurityFrameAncestorsPolicy
  = null`, the generated test host's never-resolving addresses (`Server=smoke.invalid`,
  `https://appmanagement.invalid/`), and a commercial Gateway's ended-session check
  (`GetRequiredService<ISessionCutoffs>().IsEnded(` — registered without it, the cutoffs refuse nothing).
- **NOT CHECKED.** doctor also lists the code lines of the current `Program.cs` files that the app's do not
  contain and no check covers — information, never a failure (not even with `--strict`), so "nothing is
  missing" is no longer read as "nothing differs". Asked for by Recon on 2026-12-08.
- **Correction to Tools 2.14.0's note:** it said `asdamir app doctor` lists the Server's two CSP changes. It did
  not (the Gateway's `UseApiSecurityHeaders` it did). With 2.14.1 it does.

## [Core 2.6.0 · Tools 2.14.0] — 2026-12-10 — security headers on the API tier; one framing intent on the Server

- **Core 2.6.0 — `UseApiSecurityHeaders()`** (`Asdamir.Core.Http`). An API tier's headers: `X-Content-Type-Options:
  nosniff` on every answer, and `Cache-Control: no-store` on an answer to a signed-in request unless the endpoint
  chose its own caching — a list or an exported file holds a user's data, and a cache between caller and API must
  not keep it. Written when the response starts, so refusals and error answers carry them too. Asked for by Recon,
  whose Gateway answered with no security header at all.
- **Tools 2.14.0 — the generated Gateway** calls it right after `UseTrustedProxies()`, plus `UseHsts()` outside
  Development; new generated `ApiSecurityHeadersTests` (both modes).
- **Tools 2.14.0 — the generated Server** sends ONE `Content-Security-Policy` header, with `frame-ancestors 'none'`
  — the same intent as its `X-Frame-Options: DENY`. The interactive render mode used to add a second header
  (`frame-ancestors 'self'`), which browsers applied as an intersection and which contradicted `DENY`.
- **Tools 2.14.0 — `audit localization`:** the AUD015 "used but never seeded" finding names the seed row form it
  reads, `(N'Key', N'<culture>', N'Value')`. A row with a fourth column (a category) is not read; the docs say so.
- **Tools 2.14.0 — `Microsoft.Bcl.Cryptography` is no longer pinned in the generated `Directory.Packages.props`**
  (web and mobile): Asdamir.Core 2.5.1+ carries the 10.0.16 floor in its own dependencies, so the template pin
  was a second place to update at the next advisory. Measured: a fresh app restores it at 10.0.16 with no
  warning. Noted by Recon.
- **Docs:** the 10.0.16 runtime is a stated prerequisite (a package pin does not update a server's runtime).
- **Upgrading an app:** add `app.UseApiSecurityHeaders();` and `if (!app.Environment.IsDevelopment()) app.UseHsts();`
  after `app.UseTrustedProxies();` in the Gateway; in the Server, `frame-ancestors 'none'` in the policy and
  `.AddInteractiveServerRenderMode(o => o.ContentSecurityFrameAncestorsPolicy = null)`. `asdamir app doctor`
  lists them.

## [Web 2.16.0] — 2026-12-10 — a grid column with its own cell markup

- **`AsdamirGridColumn.Template`.** A column can render its cell with markup — a status pill, a link to the
  row's page — while search, sort, CSV / Excel / PDF, copy and print keep using its `Value`, so a file carries
  the value and never the markup. Before, a screen chose between rich cells (`RowTemplate`, no export) and the
  export menu (`Columns`, text-only cells). Asked for by Recon, whose eleven lists need both.
- A grid asked to export (`ShowExport` or an `ExportProvider`) with no `Columns` still shows no export button —
  it has nothing to export by — but now logs one warning saying so instead of hiding it silently.

## [Core 2.5.1 · Data 2.9.1 · Web 2.15.1 · Payments 1.3.2 · Tools 2.13.8] — 2026-12-10 — .NET security update (CVE-2026-128145)

- **All five packages — dependency refresh, no API or behaviour change.** Microsoft's advisory of 2026-12-10
  (CVE-2026-128145 / GHSA-jhxf-6qff-p2jg, high, denial of service) covers .NET 10.0.0–10.0.15, including the
  `Microsoft.Bcl.Cryptography`, `System.Text.Json` and `System.Formats.Cbor` packages. `Microsoft.IdentityModel.Tokens`
  (all releases up to 8.25.0) asks for `Microsoft.Bcl.Cryptography` 10.0.2, so every project on Asdamir.Core
  stopped restoring with `NU1903` under warnings-as-errors. Microsoft.* / System.* move from 10.0.15 to 10.0.16
  and `Microsoft.Bcl.Cryptography` 10.0.16 is pinned; the published dependency lists carry the pin, so an app
  that takes these versions restores clean.
- **Tools 2.13.8.** Generated apps (web and mobile) pin the same 10.0.16 versions.
- **Upgrading an app:** take these versions, or add
  `<PackageVersion Include="Microsoft.Bcl.Cryptography" Version="10.0.16" />` to its `Directory.Packages.props`
  (transitive pinning is on in generated apps). Hosts should also run the .NET 10.0.16 runtime — the runtime
  itself is in the advisory, and a package update does not replace it.

## [Data 2.9.0 · Web 2.15.0 · Tools 2.13.8] — 2026-12-10 — copy and print the whole result of a server-mode grid

- **Data 2.9.0 — `ExcelExportOptions.TextCulture`.** A decimal too large for a spreadsheet number is written as
  text; by default invariant and ungrouped (`123456789012345.6789`, as in 2.8.0). With a culture it is grouped
  with that culture's separators, every digit kept — `tr-TR`: `123.456.789.012.345,6789` — so it reads like the
  number cells beside it in that language's Excel. Asked for by Recon. (Recon's other note — `0.01` shows as
  `0.0100` in a column holding four-place amounts — is by design: one format per column keeps the decimal
  separators aligned; `NumberFormats[i] = "#,##0.00##"` drops trailing zeros. The docs now say so.)
- **Web 2.15.0 — copy and print in server mode.** They read the WHOLE result under the current search and sort
  from `ItemsProvider` — page after page when the provider answers fewer rows than asked (an API capping its
  page size) — never the page on screen. New `CopyPrintRowLimit` (default 5,000): above it nothing is copied or
  printed in part; the grid says so and, with an `ExportProvider`, offers CSV. A read that stops short of the
  total is a failure, not a shorter copy. A server-mode grid without an `ExportProvider` now shows the export
  menu with Copy and Print (no file items). A copy, print or file export that fails shows "The export could not
  be completed." instead of escaping into the circuit. PDF stays in-memory only (the API tier has no PDF writer).
- **Tools 2.13.8.** A free-mode app's seed carries the two new texts (`Grid.CopyPrint.TooLarge`,
  `Grid.Export.Failed`) in tr/en/ru. No command changed.

## [Web 2.14.0 · Tools 2.13.7] — 2026-12-09 — a data grid over an API result

- **Web 2.14.0 — `AsdamirGrid` server mode.** `ItemsProvider` (`GridRequest` → `GridPage<TItem>`) reads one page
  at a time — offset, page size, search text, the sorted column's `SortKey` — and shows that page and the
  total; paging, search (debounced; an older request is cancelled) and sort go to the provider;
  `ReloadAsync()` reads the page again. `ExportProvider` exports the WHOLE result under the current search and
  sort; a server-mode grid without one offers no export (a file of the page on screen would be silently
  incomplete); `GridExportTooLargeException` offers CSV. A failed read says so instead of "No records". New:
  `AsdamirGridColumn.SortKey` (in server mode a column sorts only with one). `Items` is no longer
  `[EditorRequired]`. Asked for by Recon: 11 of its 12 lists are read from the API page by page.
- **Tools 2.13.7.** A free-mode app's seed carries the same 3 keys. No command changed.

## [Data 2.8.0 · Web 2.13.1 · Tools 2.13.6] — 2026-12-09 — Excel keeps an amount's digits and places

- **Data 2.8.0 — a decimal is never rounded on its way into Excel.** A spreadsheet stores a number as an IEEE
  754 double (about 15 significant digits), and `TabularExport.WriteExcelAsync` converted every `decimal` to
  one: `123456789012345.6789` was stored as `123456789012346`. A decimal that does not survive the conversion
  is now written as a text cell, digit for digit — or, with `ExcelExportOptions.UnrepresentableDecimals =
  Refuse`, the export fails with `ExportPrecisionException` naming the row, the column and the value.
- **A decimal column shows the places its values carry.** It was a fixed `#,##0.00`, so a `decimal(19,4)`
  amount showed rounded and `0.0003` showed as `0.00`. Now the format follows the largest scale in the column
  (at most ten places); a column holding a `double` keeps two; `ExcelExportOptions.NumberFormats[index]`
  sets a column's format. **Behaviour note:** a decimal column whose values carry no places now shows none.
- **New: `TabularExport.WriteExcelWorkbookAsync` + `ExcelSheet`** — several worksheets in one workbook, each
  with its own headers and rows; the row limit counts them together; a repeated sheet name gets " (2)".
- **Web 2.13.1.** The grid's Excel export runs the same writer and behaves the same. No API change.
- **Tools 2.13.6.** Generated apps pin Data 2.8.0 and Web 2.13.1. No command or template changed.
- Found and measured by Recon (2026-12-09).

## [Web 2.13.0 · Tools 2.13.5] — 2026-12-08 — the shared dialogs in the user's language

- **Web 2.13.0 — the confirmation dialog, the close buttons and the file picker speak the user's language.**
  `AsdamirNotificationHost` (the confirmation dialog every generated app's layout hosts: title, Cancel, OK),
  the close / dismiss buttons of `AsdamirModal`, `AsdamirToaster` and `AsdamirMessageBar` (what a screen
  reader announces) and `AsdamirFilePicker`'s six texts resolve through the host's `IComponentLocalizer`
  (`Confirm.*`, `Component.Close` / `Component.Dismiss`, `FilePicker.*`). They were English for every app:
  a Turkish app's confirmation dialog read "Confirm / Cancel / OK". A value the page passes still wins; a
  translation with a broken placeholder falls back to English instead of failing the render. The phone
  input's flag image is decorative (`alt=""`; it said "Selected"). The text parameters of
  `AsdamirNotificationHost` and `AsdamirFilePicker` are `string?` (null = use the key). No public type removed.
- **Tools 2.13.5.** A free-mode app's seed carries the same 11 keys. No command changed.

## [Tools 2.13.4] — 2026-12-08 — refusals in the page's language in commercial apps

- **A commercial app's Gateway passes the user's language on to AppManagement.** Sign-in, password change
  and billing are answered by AppManagement through the app's Gateway, and AppManagement words a refusal
  by the request's `Accept-Language`. The Gateway's own call to AppManagement carried no language, so a
  refusal — the app's password policy, a wrong current password, a billing error — reached the user in the
  control plane's default language (Turkish) whatever the page showed. The Gateway now adds the caller's
  `Accept-Language` on its `appmgmt` client (`Http/ForwardCultureHandler.cs`), and the change-password page
  sends its culture. The commercial change-password request no longer carries a fixed `[MinLength(8)]`,
  which answered before AppManagement, in English. New generated `CultureForwardingTests`. **Existing
  apps:** `asdamir app doctor` lists the file and the two registration lines. No command changed.

## [Tools 2.13.3] — 2026-12-08 — the password policy in free-mode apps

- **A free-mode app applies its password policy.** Its Gateway's change-password checks the app's own
  `Password:MinLength` / `RequireUppercase` / `RequireLowercase` / `RequireDigit` / `RequireSymbol` settings
  (Core's `PasswordPolicy`, the same rules the AdminConsole applies to managed apps) after the current
  password was verified, and refuses with `422`, worded from the app's `error.password.*` texts in the page's
  language — the change-password page now sends `Accept-Language`. A wrong current password stays the same
  `400`. The seed carries the five settings with the old rule (8 characters, nothing else) and the texts in
  tr/en/ru. New generated `PasswordPolicyTests`. **Existing free-mode apps** keep the old rule; see
  `docs/cli.md` ("Which settings a new app starts with") to add it.
- **Generated test hosts no longer sign in to your SQL Server.** The test host's connection string pointed
  at `localhost,1433` as `sa`, under a comment saying it was never used; the host connects at startup, and
  one run of a free-mode app's Gateway tests left 87 failed `sa` sign-ins in the local server's log. It now
  names a server that never resolves (`smoke.invalid`). Both modes. No command changed.

## [Web 2.12.0 · Tools 2.13.2] — 2026-12-08 — the data grid in the user's language

- **Web 2.12.0 — `AsdamirGrid` speaks the user's language without help from the page.** Every text it shows
  — search label and placeholder, the empty row, the action column, the export button and menu, refresh and
  pager tooltips, the footer's "1–25 of 37", the export sheet name — comes from the host's
  `IComponentLocalizer` under a `Grid.*` key (17 keys; `docs/ui-components.md`, "The grid's own text"). A
  value the page passes still wins. Before, they defaulted to Turkish literals and the footer had no
  parameter at all. **Upgrade note:** a host with no component localizer now shows English where it showed
  Turkish; the text parameters are `string?` (null = use the key). No public type removed.
- **Tools 2.13.2.** A free-mode app's seed carries the same 17 keys in tr/en/ru. No command changed.

## [Core 2.5.0 · Tools 2.13.1] — 2026-12-08 — a password policy

### Added
- **Asdamir.Core 2.5.0:** `Asdamir.Core.Validation.PasswordPolicy` — the rules a new password must meet: a
  minimum length (held between 8 and 128) and four switches — upper-case, lower-case, digit, symbol. Read by
  setting name (`Password:MinLength`, `Password:RequireUppercase`, `Password:RequireLowercase`,
  `Password:RequireDigit`, `Password:RequireSymbol`) through `PasswordPolicy.From(key => configuration[key])`;
  `Check(password)` lists every rule the password fails. Characters are counted and classified by Unicode
  ("Ş" is upper-case, an emoji is one character). Check it where a password is set, never at sign-in. No
  existing member changed. See `docs/fundamentals/authentication.md`, "Password policy".
- **Asdamir.Tools 2.13.1:** a new commercial app's registration script seeds the app's five `Password:*`
  settings with values that change nothing (8, off). No command changed.

## [Web 2.11.1] — 2026-12-07 — the grid's Excel file is the API tier's Excel file

### Fixed
- **The grid's Excel export failed on a title Excel cannot use as a sheet name** (more than 31 characters,
  or one of `: \ / ? * [ ]`) and on a cell longer than 32,767 characters, and wrote a `DateTimeOffset` as
  text. Both packages now compile ONE writer (`ExcelSheetWriter`, internal, linked from Asdamir.Data into
  Asdamir.Web), so the grid's file is `TabularExport`'s: one format per column, no per-row shading or cell
  borders. No public type changed; Asdamir.Data's behaviour is unchanged.

## [Web 2.11.0 · Tools 2.13.0] — 2026-12-06 — a UI host's connection settings are its own configuration

### Added
- **Asdamir.Web 2.11.0:** `AddAsdamirConnectionSettings(builder.Configuration)` (namespace
  `Asdamir.Web.Hosting`, on the builder `AddInteractiveServerComponents()` returns). A UI host reads its
  Blazor connection settings from its own configuration — `Blazor:ClientTimeoutSeconds`,
  `KeepAliveIntervalSeconds`, `HandshakeTimeoutSeconds`, `JSInteropTimeoutSeconds`,
  `DisconnectedCircuitRetentionMinutes` — when the options are built, not at registration. An absent key keeps
  the ASP.NET Core default; a value that cannot work with the browser client (keep-alive above 15 s, client
  timeout under 30 s, not a number, out of range) stops the host at startup naming the key. New public types
  `BlazorConnectionSettings`, `BlazorConnectionValues`; none removed.
- **Tools 2.13.0:** the generated Server calls it. *Existing apps:* add the call after
  `AddInteractiveServerComponents()` and pin Web 2.11.0 (`asdamir app doctor` lists it). The five `Blazor:*`
  rows older commercial apps were registered with were read by nothing; AppManagement removes them
  (`AsdamirVault_202`) — they cannot be delivered, because the options are built before the host listens.

### Fixed
- **Tools 2.13.0 — a commercial app's test host could reach a running control plane.** The generated
  `SmokeFactory` pointed `AdminConsole:BaseUrl` at `https://localhost:5202/` and bound only some of its named
  HTTP clients to the stand-in; the log and audit forwarders went to the network, signed with the app's service
  key from user secrets. The address is now `https://appmanagement.invalid/` (never resolves) and every named
  client answers from the stand-in (`ConfigureAll<HttpClientFactoryOptions>`). New generated
  `AppManagementIsolationTests`.
- **Tools 2.13.0 — every generated host logs to its own Serilog logger** (`preserveStaticLogger: true` on
  `UseSerilog`, Gateway and Server). With the process-wide `Log.Logger`, test hosts in one process wrote into
  each other's sinks and disposing one silenced the others.
- *Existing commercial apps (test projects):* point `SmokeFactory`'s `AdminConsole:BaseUrl` at
  `https://appmanagement.invalid/`, bind the stand-in with one `services.ConfigureAll<HttpClientFactoryOptions>(…)`,
  add `preserveStaticLogger: true` to both `UseSerilog` calls, and copy `AppManagementIsolationTests.cs` from a
  freshly generated app.

## [Tools 2.12.6] — 2026-12-06 — an inactive setting row does not apply in a free-mode app

### Fixed
- A free-mode app's session answer (`gateway/client-settings`) read the settings through
  `dbo.AppConfiguration_GetAll`, which returned every row, while the sign-in rules and the rest of the
  Gateway read active rows only: a row switched off (`IsActive = 0`) still set the session timeout. The
  procedure now returns active rows, as its comment always said. *Apps generated earlier:* restate the
  procedure in a new migration (`docs/cli.md`).

## [Tools 2.12.5] — 2026-12-06 — a free-mode app's code length is its setting

### Fixed
- **Free mode: a two-factor code was six digits whatever the app set.** `Security.Otp.CodeLength` (4–9, seeded
  `6`) now decides it, leading zeros kept. The sign-in settings (`Security:MaxLoginAttempts`,
  `Security:LockoutMinutes`, `Security.Otp.TtlMinutes` / `MaxAttempts` / `CodeLength`) are read the way
  AppManagement reads a commercial app's: not a positive number → the default (before, a value such as `abc`
  failed every sign-in), outside the range → brought to its edge.
- **Free-mode settings were seeded with the word `string` as their type**; they carry the type code now
  (`1` number, `2` true/false), like `register_<app>.sql`. A free-mode app is seeded with 14 settings.

- **Both modes: a request-limit row that was not a number failed every request of the app.** The generated
  limiter reads `RateLimiting:*` on every request (Tools 2.12.0); it read them with `GetValue`, which throws on
  `ten` or `yes` — inside the limiter, so every endpoint, the health probe included, answered 500. A value that
  is not a positive number (or not `true`/`false` for `Enabled`) now leaves the default. New generated test
  `A_limit_value_that_is_not_a_number_leaves_the_default_instead_of_failing_every_request`.

*Existing free-mode apps:* see `docs/cli.md`, "The code's length is the app's setting". *Existing apps (both
modes) with the 2.12.0 limiter block:* replace its `Positive` line and the `GetValue("RateLimiting:Global:Enabled",
false)` call with the two helpers from a freshly generated `Program.cs`.

## [Tools 2.12.4] — 2026-12-06 — running an app's registration again keeps the operator's settings

### Fixed
- **`register_<app>.sql` and `seed_billing.sql` wrote every setting back to its default when run again**: an
  operator's session timeout or sign-in rule returned to the shipped value, and a re-run of the billing seed
  blanked the Paddle API key and webhook secret an operator had entered. Both now add only the settings the
  app lacks. Scripts generated by an earlier Tools still overwrite — generate the script again (or run only
  the parts you need) before re-running it on a live app. Proven by an E2E test that runs both scripts twice
  against a real vault with an operator's change in between.

## [Tools 2.12.3] — 2026-12-06 — a new app's settings are seeded with their type

### Changed
- The generated `register_<app>.sql` seeds each setting with its type code (`1` number, `2` true/false).
  AppManagement shows the type in the operator's language and refuses a saved value that does not fit it
  (a number, `true`/`false`, a JSON document) — before, a value the app's reader could not parse looked
  saved and changed nothing. Scripts generated earlier store the word `string`; they keep working and their
  rows show as text. `seed_billing.sql` does the same, and no longer describes `Payment:Paddle:Environment`
  as `sandbox | production` (the values are `sandbox` and `live`).

## [Tools 2.12.2] — 2026-12-06 — a changed request limit is proven to reach the running app

Reported by Recon: an app upgraded to the settings delivery of 2.11.0 with its limiter block from 2026-11
left unchanged passed every generated test, and its limit never followed a changed row.

### Added
- Generated test (commercial) `A_limit_changed_in_AppManagement_reaches_the_running_limiter`: the row
  changes after startup, the reader refreshes, and the new limit is the one counted. The generated test
  host's settings answer can be changed after startup (`SmokeFactory.AppSettings`).
- `asdamir app doctor` reports a request-limit block older than 2.12.0 as missing wiring ("request limits
  that follow the app's settings").

### Fixed
- `docs/cli.md` said the delivery test catches an old limiter block. It catches a block that reads its
  values before `AddRateLimiter(...)`; one that reads them inside that call but outside the policy takes
  the startup row and passes. The note now says which test catches which.

## [Tools 2.12.1] — 2026-12-05 — generated apps pin Asdamir.Web 2.10.1

### Changed
- `asdamir new app` pins Asdamir.Web 2.10.1. No command or template changed.

## [Web 2.10.1 · Tools 2.12.0 · AppManagement] — 2026-12-05 — grid exports leave through the download service; an optional general request limit

### Changed
- **Asdamir.Web 2.10.1:** `AsdamirGrid`'s export menu (CSV, Excel, PDF) hands its file to the browser
  through `IFileDownloadService` — in pieces, offered only when all of it arrived — instead of as base64
  text in one script call. A host without `AddUIServices()` keeps the old way. The grid's CSV uses
  `Asdamir.Core.Export.CsvCell` for formula defusing (needs Core 2.4.0).
- **Tools 2.12.0 — generated Gateways, both modes:** an optional **general request limit** — every endpoint
  except the health probes, per client address — **off until `RateLimiting:Global:Enabled` is `true`**
  (`PermitLimit` / `WindowSeconds`, 600 / 60). Both limits read their values on every request and key the
  counter by them: a changed limit applies to the next request. New apps are seeded with the three rows
  (commercial 14 settings, free mode 13). Generated apps pin Core 2.4.0 / Data 2.7.0 / Web 2.10.0; the
  Web 2.10.1 pin comes with Tools 2.12.1.
- **`AsdamirVault_198`** adds the three rows to registered apps, `Enabled` = `false`.

### Upgrade note
Switch the general limit on only when the Gateway lists its Server in `ReverseProxy:KnownProxies`;
otherwise every user arrives from the Server's address and shares one count. Apps registered before Tools
2.10.1 carry `RateLimiting:Global:PermitLimit` = 120 from the old seed — it does nothing until `Enabled`
is set, and should be reviewed before that.

## [Tools 2.11.2] — 2026-12-05 — generated apps pin Asdamir.Core 2.4.0 and Asdamir.Data 2.7.0

### Changed
- `asdamir new app` pins Core 2.4.0 and Data 2.7.0, so a new app's Gateway has `TabularExport` (below).
  No command or template changed. An existing app: raise the two pins in `Directory.Packages.props`.

## [Core 2.4.0 · Data 2.7.0] — 2026-12-05 — Excel and CSV exports produced in the API tier

### Added
- **Asdamir.Data 2.7.0 — `Asdamir.Data.Export.TabularExport`**: writes rows into a stream (a response
  body) as CSV — row by row, memory does not grow with the row count — or as an Excel workbook (ClosedXML:
  typed cells, a header that stays in view, a filter, fitted columns). Excel is built in memory, so it has a
  row limit (`ExcelExportOptions.MaxRows`, default 50,000 — measured with twelve columns: +325 MB for
  100,000 rows, +1 GB for 500,000); one row more throws `ExportTooLargeException` before anything is
  written. `ContentDisposition(name)` names the file in both spellings. Until now the Excel writer lived
  only in the UI package, so an API — the tier that owns the data — could not produce an Excel file.
  Asdamir.Data now depends on ClosedXML.
- **Asdamir.Core 2.4.0 — `Asdamir.Core.Export.CsvCell`**: the one rule for a CSV cell (quoting, invariant
  numbers, defusing text a spreadsheet would run as a formula). The grid's CSV export in Asdamir.Web uses
  the same rule from its next release.

## [Tools 2.11.1] — 2026-12-05 — generated apps pin Asdamir.Web 2.10.0

### Changed
- `asdamir new app` pins Asdamir.Web 2.10.0, so a new app has `IFileDownloadService` (below) with nothing
  to add. No command or template changed. An existing app: raise the `Asdamir.Web` pin in
  `Directory.Packages.props`.

## [Web 2.10.0] — 2026-12-05 — file download from a page without holding the file on the server

### Added
- **`IFileDownloadService`** (`Asdamir.Web.UI.Services`, registered by `AddUIServices()`): hands a stream,
  or the body of an API answer, to the user's browser as a download. The content is read a piece at a time
  and sent over the page's circuit; the server's memory does not grow with the file (measured: +1.4 MB for
  50 MB, +0.8 MB for 200 MB). The browser first receives the bytes and offers the file only when the server
  confirms everything arrived — a source that fails or ends early, a size that differs from the announced
  one, or an error answer saves nothing and throws `FileDownloadException`. File names are made safe
  (`FileDownloadName.Sanitize`); `Content-Disposition` is read with `filename*` first. No script tag and no
  script-policy change: the service imports the package's own module. See `docs/ui-components.md`.

### Why
A UI-tier page cannot link to its API (the browser holds no token), so applications read the whole file,
converted it to base64 and passed it to a script: about 3.7 times the file in server memory per download
(measured here: +317 MB building the text for 50 MB, +1.47 GB after the call), and a 200 MB file is
refused outright.

## [Data 2.6.0 · Tools 2.11.0 · AppManagement] — 2026-12-05 — a commercial app receives its own settings

A commercial app's settings live in AppManagement, and the app's own process never received them: the
sign-in request limit on an app's Settings screen changed nothing, because the Gateway read its limit from
its local configuration.

### Added
- **Asdamir.Data 2.6.0 — `AddCentralAppSettings`** (`Asdamir.Data.Configuration`): a configuration source
  filled from the control plane. Asked once before the app serves (waits up to 5 s), then every 5 minutes;
  only keys under `AllowedPrefixes` are taken, never a key that decides whom the app trusts; a row saved as
  a secret is not sent. Control plane unreachable: the app starts on its local values, logs once, retries
  every 30 s; after an answer, an outage keeps the answer. See `docs/fundamentals/configuration.md`.
- **AppManagement — `GET api/admin/auth/app-settings`**: answers an app its own non-secret rows,
  authenticated by the app's service key with a token made for this (`token_use = app-settings`).
- **`AsdamirVault_197`** adds `RateLimiting:Auth:PermitLimit` / `WindowSeconds` (10 / 60) to registered
  apps that lack them.

### Changed
- **Tools 2.11.0:** the generated commercial Gateway registers the source and takes `RateLimiting:*` from
  it; its sign-in limiter reads the two values when an address is first counted instead of copying them
  while the app is built. `asdamir new app` (commercial) seeds the two rows — eleven settings in all.
  Generated apps pin Asdamir.Data 2.6.0. New generated test
  `The_limit_set_for_this_app_in_AppManagement_is_the_one_applied`.

### Upgrade note
An app generated earlier does not ask for its settings; `asdamir app doctor` lists what to add
(`docs/cli.md`, "A commercial app receives its own settings at startup"). Once upgraded, the app's row wins
over a `RateLimiting__Auth__*` environment value.

## [Tools 2.10.2] — 2026-12-05 — a commercial app is seeded with its own sign-in rules

### Changed
- `asdamir new app` (commercial) seeds five more settings under the app — `Security:MaxLoginAttempts`,
  `Security:LockoutMinutes`, `Security.Otp.TtlMinutes`, `Security.Otp.MaxAttempts`,
  `Security.Otp.CodeLength` — nine in all. AppManagement applies them when a user signs in to that app
  (lockout limit and length; one-time code length, validity and accepted wrong entries), from the release
  that carries `AsdamirVault_196`; a rule with no row falls back to the console's own rule, and an older
  control plane ignores the five. Free mode is unchanged.

## [Tools 2.10.1] — 2026-12-05 — a new app is seeded only with settings something reads

### Changed
- `asdamir new app` seeded 28 settings for every app; in commercial mode 4 of them had a reader, in free mode
  9. The registration now seeds 4 (commercial: session timeout and token lifetimes) and 10 (free mode: those,
  the sign-in request limit, lockout and one-time-code rules — `Security:LockoutMinutes` is new on the list,
  it was read and not seeded). Removed from the seed: `App:*`, `Blazor:*`, `Features:*`, `Email:*`,
  `RateLimiting:Global:*`, `Security.Otp.CodeLength` / `CooldownSeconds`, and in commercial mode the per-app
  lockout, one-time-code and request-limit rows (the control plane applies one policy to every app).
- Apps registered earlier keep their rows; they are harmless and do nothing.

## [Data 2.5.0, Tools 2.10.0] — 2026-12-05 — a session ended in the control plane ends in the app within seconds

### Added
- **`Asdamir.Data.Sessions`** (Data 2.5.0): `ISessionCutoffs` / `CentralSessionCutoffs` — a background reader
  of the control plane's recent session cutoffs (one request per interval for the whole app) answering "was
  this token's session ended?"; `AppSessionServiceToken` (`token_use = app-sessions`);
  `AddCentralSessionCutoffs(...)`.

### Fixed
- **A user an operator signed out kept working in a managed app until the access token ran out** (15
  minutes by default): the app's Gateway had no way to learn of it. A generated commercial Gateway now
  refuses a token issued before its user's cutoff, within `Sessions:CutoffPollSeconds` (default 30).
- **The generated Server showed errors instead of ending a session whose token the Gateway refused before
  it expired** (it renewed only near expiry). A refused call now marks the token used up; the next step asks
  for a renewal, and when that is refused too the session ends and the browser goes to sign in. Both modes.

Existing apps: see `docs/cli.md` → sessions; `asdamir app doctor` lists the missing wiring.

## [Tools 2.9.1] — 2026-12-01 — `db apply` shows what a script prints; registration says when the starter admin already exists

### Fixed
- **`asdamir db apply` dropped every line a script wrote with `PRINT`.** A registration script reports its
  outcome that way ("Service key: the app already has a DIFFERENT key - left unchanged"); run through
  `db apply`, none of it reached the operator. The lines now appear indented under the file's name.
- **Registering an app whose starter-admin e-mail is already in the vault said nothing.** No user is created
  in that case (an e-mail identifies one person across the vault): the existing user is granted `Admin` on the
  new app and keeps their password, so the starter password `new app` printed opens nothing.
  `register_<app>.sql` now prints which of three cases it was (created · already this app's admin, left
  unchanged · a user outside this app, starter password does not apply), and `new app` says so under the
  starter-admin box.
- **`db apply`'s "Provide --database …" error did not mention that the connection can come from the
  environment** (`ConnectionStrings__Default`, read when no connection option is given — unchanged behaviour,
  documented in `docs/cli.md`, missing from the message and from `--help`).

Proven on a real vault (`RegisteringWithAnEmailAlreadyInTheVault_…`): with a console operator's e-mail the
registration prints the "outside this app" line, creates no second user, leaves the password hash alone and
grants `Admin`; registering the app's own admin again prints the other line. Red with the message handler
disabled. Existing apps: nothing to do — the change is in what a newly generated script prints.

## [Tools 2.9.0] — 2026-12-01 — free mode: the audit trail has a reader

### Added
- **An Audit Trail page in every new free-mode app** (`/audit-trail`, with its menu entry and texts in
  tr/en/ru): time, user, action, target, result, the **reason** a request failed or was refused, and the
  address; a search box and a "failures only" switch. It reads the new `GET gateway/audittrail`, which requires
  the new permission `audit.view` (seeded, granted to the Admin role).
- Generated `tests/<Name>.Gateway.Tests/AuditTrailViewTests.cs`: refused without the permission, answered with
  it, and a refused request comes back with its reason.

### Fixed
- **A free-mode app's audit trail could not be read by anyone.** The Gateway recorded every state-changing
  request and every refusal into `dbo.AuditLog`; the only endpoint that read it back was
  `gateway/admin/audittrail`, which accepts a control plane's service token — and a free-mode app has no
  control plane. No page, no report and no other endpoint used the table.
- **The list did not return the reason.** `AuditLog.ErrorMessage` was stored for every failed or refused
  request and `AuditLog_List` did not select it.
  It is returned as `reason`.

Proven in a browser on a freshly generated app: the page is opened from the menu and shows a refused write with
a reason only the test knows, beside the flow's own password change (success, no reason). Red without the
column, without the permission, and when the reason cannot wrap (the table then leaves the window).
Commercial apps are unchanged. Existing free-mode apps: `docs/fundamentals/audit-logging.md`.

## [Tools 2.8.4] — 2026-12-01 — free mode: encrypted settings are decrypted, a row cannot replace a key

### Fixed
- **A free-mode app handed an encrypted setting to its consumer as ciphertext.** The generated Gateway loaded
  its own `dbo.AppConfigurations` with a hand-written `SELECT [Key],[Value]` and never looked at `IsEncrypted`.
  A payment key stored the documented way (`asdamir secrets encrypt`, `IsEncrypted = 1`) reached the payment
  provider as the `v2:…` text; an encrypted number stopped the app at startup. The control plane fixed its own
  read path in Data 2.1.0; the free-mode template had not followed. The Gateway now uses
  the same source the control plane does (`AddDatabaseConfiguration` with `Encryption` set): a flagged row is
  decrypted on load, one that does not decrypt is dropped and logged, a flagged row holding plaintext is
  applied with a warning.
- **A row in that table could replace the app's signing key.** The hand-written load was added last, so it
  outranked user-secrets and the environment, and it applied every row: `Jwt:Key`, `Security:EncryptionKey`,
  `ConnectionStrings:*`. Anyone able to write one settings row could decide whose tokens the app accepts. The
  framework source refuses those keys (`DatabaseConfigurationOptions.ProtectedKeys`) and reports the row.

### Changed
- A free-mode app's settings are now re-read every five minutes; a change to a row reaches `IConfiguration`
  without a restart. Values bound once at startup (the rate limiter's limits) still need one.
- A database that cannot be reached at startup no longer leaves the app on coded defaults for the life of the
  process: the source retries and applies the table when it answers.

Proven on a freshly generated app with a real database: a second Gateway started over a table holding an
encrypted sign-in limit of 2 answers `401, 401, 429`, and reports the `Jwt:Key` row it refused. Commercial
apps are unchanged. Existing free-mode apps: `docs/cli.md`, "Settings in free mode".

## [Tools 2.8.3] — 2026-12-01 — free mode: two-factor codes stored as a digest, refresh rotation in one statement

### Fixed
- **A free-mode app stored its two-factor codes as the codes themselves** (`dbo.TwoFactorCodes.Code`,
  10 characters). The commercial control plane already stored a digest; the free-mode templates, which
  carry their own copy of the table and procedures, had not followed. Anyone able to read the table —
  a backup, a support query — could read a live code. The generated Gateway now writes
  HMAC-SHA256(key derived from `Security:EncryptionKey`, challenge token + code) as 64 hex characters, and
  `TwoFactorChallenge_Create` refuses anything that is not 64 characters long.
- **A wrong code was checked and counted in two calls** (`TwoFactorChallenge_Verify`, then
  `TwoFactorChallenge_DecrementAttempt`), so guesses sent together could all pass the check before any was
  counted. One procedure, `TwoFactorChallenge_Redeem`, now decides an attempt in one statement. Measured on a
  real database: 24 wrong guesses at once leave exactly 3 examined and the counter at 0; the right code sent
  12 times at once signs in once.
- **A free-mode app rotated a refresh token in three calls** (was it reused? is it active? revoke it), so two
  requests presenting the same token could both be given a new pair — single-use rotation was not single-use.
  The commercial control plane already did this in one statement; the free-mode templates had not followed. One procedure,
  `RefreshToken_ValidateAndRotate`, now spends the token in one statement; a token presented again after it
  was spent revokes every token of that user. Measured: 12 requests at once with one token → 1 new session.
- **A two-factor user of a free-mode app could never sign in, and nothing said why**: the code was generated,
  stored and delivered nowhere. The code now leaves through `ITwoFactorCodeSender`
  (`Auth/TwoFactorCodeSender.cs`). The generated default delivers nothing, so the sign-in is refused with the
  same opaque answer as a wrong password and the log names what is missing. Register the app's own sender to
  turn two-factor sign-in on.

### Added
- Generated free-mode test `TwoFactorSignInTests` (no database): the delivered code completes the sign-in, the
  store never receives it, a wrong code costs an attempt, an undeliverable code refuses the sign-in.

### Upgrading an existing free-mode app
See `docs/cli.md` → *Two-factor sign-in in free mode*. Commercial apps need nothing.

## [Core 2.3.1, Tools 2.8.2] — 2026-11-30 — a request the caller abandoned is not an error

### Fixed
- **`GlobalExceptionMiddleware` logged and answered a request its caller had abandoned as an unhandled 500**
  (`network.timeout`). Found in a live control plane's log: two error rows in one evening, both an app that
  restarted while a request of its was in flight. In a generated app the same row is forwarded to the central
  error list. Such a request is now logged at Information, gets status 499 and no error document.
  A cancellation that is not the caller's (an upstream call timing out) is still reported as an error.
- Tools 2.8.2 changes no template; it makes `asdamir new app` pin Core 2.3.1.

## [Core 2.3.0, Data 2.4.0, Tools 2.8.1] — 2026-11-30 — a background job is handed its run's services

### Added
- **`BackgroundRunContext.Services`** (Core 2.3.0; set by the runner in Data 2.4.0). The runner opens a
  dependency-injection scope for each run's handler, sets the run's tenant on it, and disposes it when the
  handler returns or throws. A handler resolves its repositories or engine from `context.Services` and they
  run in the right tenant with nothing to remember. Before this a handler — a singleton — had to create a
  scope and set the tenant on it by hand; one that did not had every run fail after the upgrade to Core 2.0
  ("No tenant was resolved for this scope"), with its own tests green.
- The scope is separate from the one the runner records the run's state through.

### Changed
- `BackgroundRunContext.ToString()` prints the run id and the tenant only. It used to print every member,
  the payload included.
- Reading `Services` on a context built by hand without them throws `InvalidOperationException` naming the
  fix (`new BackgroundRunContext(…) { Services = scope.ServiceProvider }`). Existing code that builds a
  context positionally still compiles; only a handler changed to read `Services` needs its tests to supply them.

### Upgrade
- Not required. A handler that creates its own scope and sets the tenant keeps working. To simplify it,
  replace that scope with `context.Services`. Both packages are needed: Core 2.3.0 alone compiles, and
  `Services` then throws at run time because the older runner does not set it.
- Tools 2.8.1 changes no template; it only makes `asdamir new app` pin these versions.

## [Web 2.9.1] — 2026-11-30 — alternating rows you can actually see

### Fixed
- **2.9.0's alternate row could not be seen.** Measured in a real app: `#f9fafc` on white, 5 levels out of 255.
  The alternate row now takes the skin's muted surface in full, and row hover moves to a tone that differs
  from both row colours (the muted surface with a little of the skin's accent).
- The browser test now requires the alternate row to differ from the panel by at least 8 levels — "different"
  alone passed on the invisible tint. Red on the 2.9.0 rule.

### Guidance
- Never make a `<td>` a flex box to lay out its buttons: it stops being a table cell, and the row's bottom
  border breaks at that column. Wrap the buttons (`<td><div class="asd-rowactions">…`).

## [Tools 2.8.0] — 2026-11-29 — a generated app's sign-in limit counts each user

### Fixed
- **In a generated app, the Gateway's "per-address" sign-in limit was one bucket for every web user.** The
  Server calls the Gateway on the user's behalf and passed no address on, so a few bad attempts by anyone
  locked everyone out, and the audit trail recorded the Server. The generated Server now passes the user's
  address on (`ForwardClientAddress()` on its Gateway clients, `UseClientAddressForwarding()`), using Core 2.2.0.
- **It takes effect once the Gateway lists the Server** in `ReverseProxy:KnownProxies` — a new, empty setting
  in the generated Gateway's `appsettings.json` with the explanation beside it (same machine: `127.0.0.1,::1`).
  Empty, the Gateway behaves as before and logs that it ignored a forwarded address.

### Changed
- Generated apps pin **Core 2.2.1** and **Web 2.9.0**.

### Existing apps
- `asdamir app doctor` lists the missing lines; add them as a freshly generated app has them, raise the pins,
  and set `ReverseProxy:KnownProxies` on the Gateway.

## [Core 2.2.1] — 2026-11-29 — a background handler's scope has no tenant: say so

### Corrected (documentation in the package — no code change)
- `BackgroundRunContext.TenantId` said scoped services "resolve tenant-correct data". They do in the runner's
  own scope; a handler that opens a scope must set the tenant on it, or — since Core 2.0 — every run fails.
  The comment now says so, with the lines to write. Found on a live app whose runs had all been failing since
  its upgrade. (Handing the handler the run's scope is tracked in the roadmap; it needs Core and Data together.)

## [Web 2.9.0] — 2026-11-29 — alternating grid rows; a form on a page

### Added (shared theme, CSS only)
- **Alternating rows in every grid.** Every second row of an `.asd-table` is tinted, in every skin (the tint
  is derived from the skin's own tokens); hover and selection still stand out. Until now all rows were one
  colour on screen — only the grid's PRINT view alternated. **This is a visible change in every app.**
- **A form on a page:** `asd-panel-body`, `asd-form`, `asd-field`, `asd-field-label`, `asd-field-hint`,
  `asd-field-error`, `asd-field-control`, `asd-form-actions`. A panel has no padding of its own; pages that
  put a form straight into one each invented their own CSS, and some forgot the padding (labels flush against
  the panel edge, a button stretched across the form). `asd-field-control` is under the border-contrast gate.

### Verification
- Browser test on the component harness, light and dark skin: odd rows share a colour, even rows share
  another, the selected row keeps its own. Red with the rule removed.

## [Core 2.2.0] — 2026-11-29 — a web UI passes its client's address to its API

### Why
- A web UI built on the framework calls its API server-side, so the API sees ONE address — the UI host's — for
  every web user. Whatever the API does per address is then done once for everybody: a per-address sign-in
  limit is a single bucket (a few bad attempts by anyone lock everyone out), and the audit trail records the
  UI host. This is so with or without a reverse proxy.

### Added (`Asdamir.Core.Http`)
- `ForwardClientAddress()` on an HTTP client, `AddClientAddressForwarding()`, `UseClientAddressForwarding()`,
  `ClientAddress.Current`: the UI host sends the address it saw (`X-Forwarded-For`) to its own API — inside a
  request and inside an interactive circuit. A value the browser claims, or the calling code sets, is never
  passed on. The API believes it once the UI host is listed in its `ReverseProxy:KnownProxies`.
- `UseTrustedProxies` logs a forwarded address it **ignored**, once per sender every ten minutes — an unlisted
  proxy or UI host used to be completely silent.
- See `docs/web-security.md` → *A web UI that calls its API server-side*.

### Not yet
- Generated apps: the template wiring ships with the next Tools release, after this Core is published.

## [Tools 2.7.0] — 2026-11-29 — generated apps honour a listed reverse proxy

### Added
- **Both tiers of a generated app call `AddTrustedProxies` / `UseTrustedProxies`** (Core 2.1.0), first in the
  pipeline. Behind a reverse proxy, set `ReverseProxy:KnownProxies` (or `KnownNetworks`) and the Gateway's
  per-address sign-in limit and its audit entries see the client; with nothing set, nothing changes.
- **Generated `TrustedProxyTests`** (both modes): behind a listed proxy one client's attempts do not lock out
  another; with no proxy listed, or from a caller that is not the proxy, a forwarded address buys no new
  attempts. Red when `app.UseTrustedProxies()` is removed.
- Generated apps pin **Core 2.1.0**.

### Existing apps
- `asdamir app doctor` reports the two lines as missing wiring; add them as a freshly generated app has them
  and raise the `Asdamir.Core` pin to 2.1.0.

### Known gap, stated plainly
- A sign-in made through the web UI reaches the Gateway from the app's own Server, which does not pass the
  browser's address on: for web sign-ins the per-address limit is one bucket for all users. Tracked; the fix
  builds on this release.

## [Core 2.1.0] — 2026-11-29 — the client's real address behind a reverse proxy

### Added
- **`AddTrustedProxies` / `UseTrustedProxies`** (`Asdamir.Core.Http`). Behind a reverse proxy the connection's
  address is the proxy's: a per-address sign-in limit collapses into one bucket for everybody and the audit
  trail records the proxy. The forwarded address is now honoured — **only** from the addresses listed in
  `ReverseProxy:KnownProxies` / `ReverseProxy:KnownNetworks`. With none listed (the default) nothing changes.
  Loopback is not trusted implicitly; a setting that cannot be read stops the application at startup.
  See `docs/web-security.md` → *Behind a reverse proxy*.

### Why it is off by default
- An application that believes `X-Forwarded-For` from any sender lets a caller choose its own address — a
  fresh set of sign-in attempts per request, and any address in the audit trail.

### Not yet
- Generated apps: the template wiring ships with the next Tools release, after this Core is published.

## [Tools 2.6.3] — 2026-11-29 — generated apps pin Web 2.8.1

- `asdamir new app` pins `Asdamir.Web` **2.8.1** (the theme provider needs no host script). No other change.

## [Web 2.8.1] — 2026-11-29 — the theme provider needs no host script

### Fixed
- **`AsdamirThemeProvider` threw on first render in a host that did not define `window.asdGetAttr`.** The
  component read the page's skin and mode through that global, which every host's `App.razor` had to define
  by hand. It now imports the package's own module (`js/asdamir-theme.js`). No change for existing hosts: a
  host that still defines the global is unaffected.

### Verification
- Browser tests on the component harness, in a host with no such global: three skins give their accent and
  mode on the design-theme element AND on the design token components read; a page declaring no skin keeps
  the default (control). With the old call restored, all four fail.
- The list of package components that depend on host-provided script is now **empty**.

## [Tools 2.6.2] — 2026-11-29 — throttled sign-in attempts are in the audit trail

### Fixed
- **A request the rate limiter turned away (`429`) left no audit entry in a generated app.** A
  password-guessing run that hit the limit was invisible in the trail from that moment on: the attempts before
  the limit were recorded as failed sign-ins, the hundreds after it as nothing. The generated refusal
  middleware now records it **once a minute per address**, as a `failure` under the action it was aimed at
  (`auth.login`), with the reason
  `429 — refused before the action ran: too many requests from this address (recorded once a minute)`.
  A new generated test pins it.

### Decided
- A request rejected by validation (`400`) stays out of the trail: nothing was attempted against the data and
  nobody was refused access.

### Existing generated apps
- Take the current `src/<App>.Gateway/Audit/Audit.cs` from a freshly generated app (`asdamir app doctor`
  lists the file as different).

## [Tools 2.6.1] — 2026-11-29 — generated tests that pass off the generating machine

### Fixed
- **A free-mode app's generated Gateway tests failed on every machine except the one that generated the app.**
  The host refuses to start without `Security:EncryptionKey`, `new app` puts that key into the developer's
  user secrets, and the generated test host set no value of its own — so a fresh clone or a build server saw
  ten red tests in an untouched app. The generated `SmokeFactory` now sets a test value. **Existing free-mode
  apps:** add one line to `tests/<Api>.Tests/SmokeFactory.cs` —
  `builder.UseSetting("Security:EncryptionKey", "smoke-test-encryption-key-not-a-secret-0123456789");`.

### Added
- **`SignInRateLimitTests` in every generated app (both modes):** the eleventh request to
  `gateway/auth/login` within a minute answers 429, the first ten are answered by the endpoint, and an
  endpoint outside the credential controller is not limited. It fails when the `"auth"` policy or
  `app.UseRateLimiter()` is removed from `Program.cs`.

### Verification
- The scaffold suite now runs a free-mode app's tests (it only built the Gateway before), generated with
  `--no-secrets`; proven red with the fix removed.

## [Tools 2.6.0] — 2026-11-29 — `asdamir app doctor`: what an older app is missing

A fix made in a template reaches only the apps generated afterwards.

### Added
- **`asdamir app doctor`** — read-only. Generates a reference app with the same name and mode through the
  real `new app` path and reports what the app lacks: framework-owned files (missing or different), wiring
  calls of `Program.cs`, `gateway/…` routes the Server calls and the Gateway does not serve, browser helpers,
  `Asdamir.*` pins behind. Exit `0` nothing missing, `1` something is, `64` usage. Deliberate differences go
  into `.asdamir/doctor-accepted.txt` with a reason; an entry that matches nothing any more fails.
- **`.asdamir/template.json`** in every generated app: the tool version, the mode and the list of
  framework-owned files.

### What it finds
- On an app never upgraded since 1.0: 26 things missing (tenant middleware, audit plumbing, session store,
  the app's own cookie name, the client-settings route, package pins, …).
- On two apps that had been brought up to date by hand: the sign-in endpoints had no attempt limit — the auth
  controller named a rate-limit policy that was never registered.

### Not covered
- Behaviour inside files the app owns; wiring done outside `Program.cs`; database content.

## [Tools 2.5.2] — 2026-11-29 — — apps on one host no longer sign each other out

### Fixed
- **One session cookie was shared by every Asdamir app on a host.** A browser keeps cookies per HOST — not per
  port, not per path — and every generated app used the default name. Signing in to one overwrote the others'
  session; their next request was redirected to the login page with no warning. A generated app's cookie is
  now its own, `asd_session_<app>`. **Users are signed out once** when an app moves to the new name.
- **Reading a long list counted as doing nothing.** The inactivity detector now counts wheel / trackpad and
  touch input; it listened for `scroll` in the bubble phase, and `scroll` does not bubble. Script-driven
  scrolling deliberately does not count.
- **Working in one tab did not keep the app's other tabs signed in.** Tabs of one app now share activity.

### Not changed
- The default idle time stays 5 minutes (+30 seconds warning); it is the app's own setting since 2.5.1.

## [Tools 2.5.1] — 2026-11-29 — — two defects of generated apps, seen on a running install

### Fixed
- **A commercial app ignored the session timeout an operator set for it.** The generated Server asks its
  Gateway for `gateway/client-settings` on every page; a commercial Gateway had no such route, the call was
  refused (401), and the Server silently used its defaults (5 minutes / 30 seconds). The generated Gateway now
  relays the control plane's answer for the app. Unreachable → the defaults, never an error. Requires a control
  plane that serves `api/admin/auth/app-client-settings`.
- **A sign-in was audited as `auth.post`, by nobody.** Every action of the generated auth controller had the
  same label and an empty user. They are now `auth.login`, `auth.twofactor`, `auth.change-password` and
  `auth.forgot-password`, and the ones that carry an e-mail name that account. Renewing a token is no longer
  audited. Both modes.

### Changed
- Generated tests never call the control plane: the test host answers for it.

### Not covered
- The action and reason texts in the trail are stored as written, not translated.
- An app generated earlier needs these by hand; see *Audit Logging*.

## [Data 2.3.0 · Tools 2.5.0] — 2026-11-29 — audit entries survive a killed process

A managed app held its undelivered audit entries in memory. A clean stop wrote them to the log; a **kill** — an
out-of-memory kill, a crashed container, a forced redeploy — lost them without a line.

### Added
- **Data 2.3.0 — `CentralAuditOptions.SpoolDirectory` / `SpoolMaxBytes`.** With a directory set, every entry is
  appended to a file before the request that produced it returns and removed only after the control plane
  accepted it. The next start delivers what an earlier process left, including the file a killed process was
  still writing. Files are readable by the process's user only. Without a directory nothing changes.
- **Tools 2.5.0 — generated commercial apps use it** (`./audit-spool`, config `Audit:SpoolDirectory`); the
  folder is in `.gitignore` and the generated test host uses a temporary one.

### Changed
- **Tools 2.5.0 — generated apps test with bunit 2.15.2** (was 1.40.0) and no longer suppress the AngleSharp
  advisory `GHSA-pgww-w46g-26qg`. An existing app moves by raising the pin, renaming `TestContext` →
  `BunitContext` and `RenderComponent` → `Render`, and deleting the `NuGetAuditSuppress` line.
- **Tools 2.5.0 — the CLI runs on System.CommandLine 2.0.15** (was a 2022 beta). No command, flag or exit
  code changed; help text is laid out by the new library and differs in spacing.

### Not covered
- Power loss in the instant of the write; a spool directory that does not outlive the process; a full spool
  (64 MB by default), beyond which a new entry goes to the log as before.

## [Tools 2.4.1] — 2026-11-29 — a refused write is in the audit trail, and never as a success

Two defects in a generated app's audit trail.

**A write refused before its action ran left no entry.** The trail is written by an action filter, and a filter
runs only when the action does: a request refused at authentication, at the tenant check or at authorization
(401 / 403) never reached it. A user without the permission could attempt a delete and the trail would not
show it.

**A write refused with `Forbid()` was recorded as a success.** `Forbid()` and `Challenge()` carry no status
code until they execute; the filter read the response's still-untouched 200.

### Fixed
- `AuditRefusalMiddleware` (both modes) records refused state-changing requests, from outside the exception
  handler so that a refusal raised as an exception is seen too. One entry per request. Unsigned refusals are
  bounded to 20 a minute per address; a signed-in user's are never dropped.
- The filter reads `Forbid()`/`Challenge()` as failures.

### Added
- `tests/<App>.Gateway.Tests/AuditTrailTests.cs` (six tests, no database) and a test host that keeps audit
  entries in memory — it runs in Development and would otherwise write into whatever that machine's settings
  point at.

### Not covered
- Requests rejected by automatic model validation (400) or the rate limiter (429) are still not recorded.
- An app generated earlier gets none of this until its Gateway is updated by hand
  (*Audit Logging → Refused requests are recorded too*).

## [Data 2.2.0 · Tools 2.4.0] — 2026-11-29 — a managed app's audit trail reaches the console

A commercial app generated by `asdamir new app` recorded its audit entries in its own database and offered them
at `gateway/admin/audittrail`. The console's Audit Trail screen reads the control plane's central table and never
called that endpoint, so an operator saw the console's own actions and nothing of any managed app. Measured on
a running install: three registered apps, zero central audit rows for any of them.

### Added
- **`Asdamir.Data.Audit` (Data 2.2.0)** — `ICentralAuditWriter` and the background `CentralAuditForwarder`
  behind it (`AddCentralAuditForwarding`), `CentralAuditEntry` (the wire shape), `AppAuditServiceToken`
  (`token_use=app-audit`). A request never waits for a delivery; a failed delivery is retried for as long as
  the host runs; every entry has its own id, so a retry stores nothing twice; an entry the process gives up
  on (queue full, refused as malformed, host stopped while the control plane was away) is written to the
  application log in full. The queue is in memory: entries queued when the process is killed are lost.
- **Control plane** — the commercial AppManagement accepts the deliveries at `POST api/admin/audit/ingest`
  (the app is resolved from the service token, never from the body) and shows them on its Audit Trail screen.

### Changed
- **`asdamir new app`, commercial (Tools 2.4.0)** — the generated Gateway delivers its audit entries to the
  control plane. It gets no `dbo.AuditLog` table or procedures and no `AuditTrailController`; the filter,
  `[AuditAction]` and `[SkipAudit]` are unchanged. **Free mode is unchanged** (own table, own endpoint).
- `secrets check-gateways` reaches its verdict for such an app through the control request added in 2.3.2,
  since the app no longer serves the probed endpoint.

### Upgrading
- The control plane must be on the release that serves the ingest endpoint before an app delivers to it.
- An app generated earlier keeps working as it was and stays invisible on the console's screen until it is
  moved: `docs/fundamentals/audit-logging.md` → *Moving an existing commercial app to the central trail*.

## [Tools 2.3.2] — 2026-11-28 — the key check decides for an app without the probe endpoint

### Fixed
- **`secrets check-gateways` could never report `ACCEPTED` for an app that does not serve
  `gateway/admin/audittrail`.** The probe got a `404`, the row was `INCONCLUSIVE`, the command exited `1` —
  and the documented gate to the signing-key switch was unreachable although the Gateway trusted the key.
  On a `404` the check now sends one control request: the same GET signed with a key generated on the spot.
  A Gateway that authenticates before it routes refuses that one with a `401` naming the signature; the row
  is then `ACCEPTED`, with the evidence in the detail. If the control gets the same `404`, the row stays
  `INCONCLUSIVE`. Nothing else about the classification changed; a `403` or a `401` still needs one request.

## [Tools 2.3.1] — 2026-11-28 — published 2026-11-28 — a new commercial app passes the framework's own lint

### Fixed
- **A freshly generated commercial app failed `asdamir audit lint`** — `AUD001` (bare `new HttpClient`) on a
  line of the generated Gateway's `Program.cs`, since the 2.0 templates. The line is deliberate (one client
  for the process lifetime, created before the DI container exists, to fetch the control plane's key set in
  Development); it now carries the suppression and its reason. Free-mode apps were not affected. A test now
  runs the lint over the real output of `new app` in both modes.

### Docs
- `docs/secret-rotation.md` → step 1: what an app generated **before** 2.0 needs besides `JwtKeyMaterial` —
  the app-boundary check (such a Gateway accepts another app's user token) and the orchestration audience.

## [Unreleased] — docs — what the 1.x → 2.0 upgrade guide did not say

- `docs/fundamentals/multi-tenancy.md` → "Upgrading from 1.x" gains a hand checklist from upgrading two real
  applications: the tenant middleware an older generated app may never have called, `ClaimsTenantResolver`,
  `[AllowWithoutTenant]` for control-plane endpoints, the `error.tenant.unresolved` seed, and why test tokens
  need a `tid` claim (a tenant refusal and a permission refusal are both 403). No package change.

## [Tools 2.3.0] — 2026-11-28 — published 2026-11-28 — the vault connection without a password on the command line

### Added
- **`ASDAMIR_VAULT_CONNECTION`.** Commands that work on AsdamirVault read their connection string from this
  environment variable when `--connection` is not given: `secrets rotate-key`, `secrets encrypt-plaintext`,
  `secrets check-gateways`, `localization verify`, `audit verify-signatures`. Together with
  `ASDAMIR_ENCRYPTION_KEY` (and the old/new key variables) a rotation or an encryption pass can run with no
  secret in the process list or the shell history. `--connection` wins when both are present; a connection
  taken from the environment is announced on standard error.

### Changed
- `audit verify-signatures`: `--connection` is no longer required by the parser (the environment variable
  is an equal source). With neither, it is still a usage error (`64`) before anything is read — the message
  is now *"No connection. Pass --connection or set ASDAMIR_VAULT_CONNECTION…"*.

Not covered: commands that work on an application's own database (`db apply`, `new entity/feature --apply`,
`rollback`).

## [Tools 2.2.1] — 2026-11-28 — published 2026-11-28 — a mistyped command line no longer prints secrets

### Security
- **A parse error printed argument values.** For every token it could not place, the parser reported
  `Unrecognized command or argument '<token>'`. After an unknown subcommand — a typo, or a command a
  not-yet-updated binary does not have — that is the rest of the line, so a `--connection` string with its
  password and a `--key` value went to the terminal (and into any log capturing it). The tool now reports
  parse errors itself: an option is named without whatever follows `=` or `:`, an unknown subcommand is
  named, and every other unplaced token is counted, not shown. Exit code (`64`) and the help that follows
  are unchanged.

### Changed
- The wording of two messages: `Unrecognized option '--x'.` and `Unrecognized command 'x'.` replace
  `Unrecognized command or argument 'x'.` A script matching the old text needs updating.

Prefer the `ASDAMIR_*` environment variables for keys (`ASDAMIR_ENCRYPTION_KEY`, …): a value that is never
an argument cannot be echoed, logged by a shell, or read from the process list.

## [Tools 2.2.0] — 2026-11-28 — published 2026-11-28 — encrypt the secrets that are still plaintext

### Added
- **`asdamir secrets encrypt-plaintext`** — encrypts every secret setting in AsdamirVault that is still
  stored as plaintext (saved before the console encrypted on save, or written by a seed or script) and
  flags it encrypted. Dry-run by default, one transaction with `--apply`, values never printed. Exit `1`
  when a setting is encrypted under a different key (named, left untouched). Idempotent.

### Fixed
- **`secrets rotate-key` ignored the database named in `--connection`.** `--database` defaulted to
  `AsdamirVault` and a non-empty value overrides the connection string's catalog, so with a full connection
  string the command always worked on a database called `AsdamirVault` on that server. A vault under another
  name was never rotated (or the wrong database was). `--database` now overrides only when given.
- `rotate-key` meeting a row flagged encrypted but holding plaintext aborted with *"cannot be decrypted with
  the OLD key… check --old-key"* — the key was not the problem. It now names the row and the command that
  fixes it, and prints how many plaintext secret settings were outside the rotation.

## [Web 2.8.0 · Tools 2.1.5] — 2026-11-28 — published 2026-11-28 — generated apps show component text in their own language

### Added
- **`ApiComponentLocalizer`** (Asdamir.Web): an `IComponentLocalizer` that answers from the application's
  DB-backed `ApiStringLocalizer`. With it registered, the framework's own components — barcode scanner, text
  recognition, phone input — show their buttons, messages and country names in the current culture. A key
  that is not seeded still falls back to the component's English text.
- **Tools 2.1.5: `asdamir new app` registers it** in the generated Server, and `--mode free` seeds the 156
  component text keys (tr-TR / en-US / ru-RU) into the app's own database.

### Fixed
- A generated app showed this text in English in every culture: the generated Server registered no
  component localizer, and nothing seeded the keys for it.

### Upgrade
- An app generated earlier: add
  `builder.Services.AddSingleton<IComponentLocalizer, ApiComponentLocalizer>();` next to
  `AddSingleton<ApiStringLocalizer>()`. A managed app needs nothing else once its control plane has applied
  `AsdamirVault_160`; a free-mode app also needs the component rows in its own `LocalizationResource`
  (copy them from a freshly generated app's `db/` seed).

### Known gaps
- Not driven in a browser inside a generated app: no generated page uses these components. The bridge, the
  seeds and the inheritance are each tested (unit, gate, real SQL); the composition is covered only by the
  generated app compiling with the registration.

## [Web 2.7.1 · Tools 2.1.4] — 2026-11-28 — published 2026-11-28 — the inactivity sign-out works; the phone input renders everywhere

### Fixed
- **The inactivity sign-out (`SessionActivityTracker` + `AutoLogoutService`) did nothing.** It called a
  `window.SecurityFramework` object that no file defined; the call threw, was logged, and monitoring never
  started — no warning and no sign-out. The service now imports its own module
  (`js/asdamir-session-activity.js`), which reports pointer, keyboard, wheel, scroll and touch activity at
  most once a second.
  **Behaviour change on upgrade:** an app that renders `SessionActivityTracker` will now warn and sign out
  idle users as `AutoLogoutOptions` says (defaults: warn at 4 min, sign out at 5 min). Apps generated by
  `asdamir new app` use their own session-timeout component and are not affected.
- The tracker asked the browser for notification permission on every first render, for a feature that
  sends no notifications. Removed.
- Timer callbacks were never marshalled onto the circuit: nothing called `SetDispatcher`. The tracker now
  hands the service its own `InvokeAsync` (`AutoLogoutService.SetCircuitInvoker`, new).
- The inactivity clock started when the service was constructed, not when monitoring began.
- **`AsdamirPhoneInput` did not render in a host that registers no `IComponentLocalizer`** — which
  includes every generated app. The service is optional now: country names and validation messages are
  English without it, and for any key a host does not translate. Two messages (`IntPhone.Error.TurkeyFormat`,
  `IntPhone.Error.InvalidFormat`) had no translation anywhere and showed as raw keys; they have English text.

### Known gaps
- The inactivity sign-out was measured in Chromium with mouse and keyboard; not on a touch device, Safari
  or Firefox, and not across several tabs of one user (each tab keeps its own clock).

**Tools 2.1.4** pins Web 2.7.1 in generated apps; no command or template behaviour changed.

## [Web 2.7.0 · Tools 2.1.3] — 2026-11-28 — published 2026-11-28 — text recognition works

### Fixed
- **The component did not read the image.** Its *Process* step waited, then showed fixed sample text with
  random confidence figures, whatever image it was given; the engine picker selected nothing. It also
  called a script no page loaded and used `eval`. It now reads the image with Tesseract.js 7.0.0, shipped
  in the package (library, worker, WebAssembly engine, and language data for English, Turkish and Russian)
  and loaded from the application's own origin. Nothing is fetched from a CDN and the image is not sent to
  a recognition service.

### Changed
- **A host's script policy must allow WebAssembly: `'wasm-unsafe-eval'` in `script-src`.** It permits
  compiling WebAssembly only, not `eval()`. Without it the component shows a message naming the directive
  and raises `OnError("policy")`. **Tools 2.1.3 adds it to the generated Server's policy**; add it by hand
  in an app generated earlier that uses this component.
- The engine picker (Azure / AWS / Google), processing mode, confidence threshold, preprocessing and
  spell-check controls are gone: none of them did anything. `ApiEndpoint` / `ApiKey` remain as parameters
  and are ignored.
- Accepted files are PNG, JPEG, BMP, GIF and WebP. PDF and TIFF were offered before and cannot be read.
- The Asdamir.Web package is about 12 MB larger (it was under 1 MB): the engine is ~4 MB and each language
  2–3 MB.

### Added
- `Language` (`eng` / `tur` / `rus`, default from the UI culture), `OnError`, and real `OnTextExtracted` /
  `OnImageProcessed` callbacks (both existed and were never raised). `ShowConfiguration`, `ShowPreview`
  and `ShowResults` now do what they say.
- Text and messages resolve through an optional `IComponentLocalizer` (`Ocr.*` keys), English otherwise.
- Licence texts for Tesseract.js, its engine and the language data in `js/THIRD-PARTY-NOTICES.txt`.

### Removed
- `js/ocr.js`, `js/ocr-component.js` and the old `js/tesseract.min.js` (replaced by `js/ocr/`).

### Known gaps
- Verified in Chromium on synthetic images (clean printed text) and a simulated camera. Not measured:
  real photographs, handwriting, phones, Safari, Firefox.
- Three languages only; a host cannot add another without rebuilding the package.

**Tools 2.1.3** pins Web 2.7.0 in generated apps and adds `'wasm-unsafe-eval'` to the generated Server's
script policy. No command changed.

## [Web 2.6.0] — 2026-11-28 — published 2026-11-28 — the barcode scanner works

### Fixed
- **`AsdamirBarcodeScanner` did not work in any application that had not been set up by hand, and did not
  render at all in a generated app.** Two separate causes:
  - *Start* called a `window.BarcodeReader` object from a script no page loaded. The component now imports
    its own module (`js/asdamir-barcode.js`), which loads the bundled Quagga 0.12.1 from the application's
    origin. No script tag is needed and it runs under `script-src 'self'`. The old `js/barcode.js` is removed.
  - It injected `IComponentLocalizer`, which the package does not register. The service is now optional;
    without it (or for a key the host has not translated) the component shows English text.
- **The library's default settings read only some barcode sizes.** Measured on EAN-13 images with bars
  2–5 px wide in a 640×480 frame, the defaults read one size of four; the component now uses settings that
  read all four.
- **Stop left the camera's video element behind**, so a second Start stacked a second viewport. Stop now
  switches the camera off and empties the viewport.

### Added
- `OnError` (reason: `denied`, `nocamera`, `unsupported`, `library`, `failed`) plus a message under the
  viewport — previously a refused camera permission produced nothing visible.
- `Readers` — choose the barcode formats to read.
- A code that stays in view is reported once (and again after a different code or a 1.5 s pause); it used to
  be reported on every decoded frame.
- Quagga's MIT licence text in `js/THIRD-PARTY-NOTICES.txt` (the file shipped is byte-identical to
  `quagga@0.12.1` on npm).

### Known gaps
- Verified in Chromium with a simulated camera; not measured on a physical camera, a phone, Safari or Firefox.
- `AsdamirOcrScanner` did not read images in this version (fixed in 2.7.0).
- `AsdamirPhoneInput` still requires the host to register `IComponentLocalizer`.

## [Data 2.1.0 · Web 2.5.0 · Tools 2.1.2] — 2026-11-28 — published 2026-11-28 — charts work; encrypted configuration values are decrypted

### Fixed
- **`AsdamirChart` drew nothing unless the host page had been set up by hand.** It called a
  `window.fluentCharts` object from a script no page loaded, which fetched Chart.js from a CDN — blocked by
  a strict script policy — while the copy shipped in the package was a 190-byte placeholder. The package now
  **bundles Chart.js 4.4.9** (MIT; `_content/Asdamir.Web/js/THIRD-PARTY-NOTICES.txt`) and the component
  loads it from the application's own origin through its own module (`js/asdamir-chart.js`). No script tag,
  no CDN allowance, works under `script-src 'self'`.
- **The chart was not drawn on first load.** The first draw was gated on the first render, which happened
  while the component still reported "loading"; only a later refresh drew it. It now draws as soon as the
  canvas is on the page, and a refresh or type change redraws the same canvas instead of replacing it.
- A chart whose library cannot be loaded shows its error note with *Retry* instead of an empty box.

### Changed
- **`AsdamirChart` date axis (`UseTimeScale`)** is sent as labels formatted with `DateFormat` on a category
  axis. A Chart.js time axis needs a separate date-adapter library the package does not carry; without one
  it threw.

### Added
- **`DatabaseConfigurationOptions.Encryption` (Data 2.1.0).** When set, rows flagged `IsEncrypted = 1` are
  decrypted before they reach `IConfiguration`, so options binding receives the secret itself. A value that
  does not decrypt is **dropped** and logged (`CONFIG_SECRET_UNDECRYPTABLE`) — never passed on as
  ciphertext; a flagged value that is not ciphertext is applied as stored and logged as a warning. Opt-in:
  without it the provider reads and behaves exactly as before. See `docs/fundamentals/configuration.md`.
- `AsdamirChart<T>.ChartModulePath`.

### Tools 2.1.2
- Generated apps pin `Asdamir.Web` 2.5.0 and `Asdamir.Data` 2.1.0. No command or template behaviour changed.

## [Web 2.4.0] — 2026-11-28 — published 2026-11-28 — the signature pad works

### Fixed
- **`AsdamirSignaturePad` could not be drawn on, and every one of its buttons threw.** The component called
  twelve functions on a `window.enterpriseUtils` object that no script — in the package or in any host —
  defined. It now imports its own module, `_content/Asdamir.Web/js/asdamir-signature.js`, so a host needs no
  script tag and it runs under an enforced `script-src 'self'`. What that module does: drawing with mouse,
  pen or touch; exact undo / redo; clear; templates; **PNG**, **SVG** (one vector path per stroke) and
  **PDF** (one A4 page, with the signer details printed beneath the signature) export. The drawing now
  survives the fullscreen toggle, the stroke counter after loading a template is the real count (it was a
  hardcoded 10), and the *Save* / *Validate & Save* confirm buttons enable as the name is typed (they used
  to need a click elsewhere first). The canvas no longer sends every mouse and touch move to the server.
- **`AsdamirRetryMonitor` → Export** and **`SecurityDashboard` → Export** threw for the same reason (a
  window global nothing loaded; the dashboard also passed the content and the MIME type in swapped order).
  Both now download through the package's `asdamir-download.js` module.

### Added
- `AsdamirSignaturePad.SignatureModulePath` and `AsdamirRetryMonitor.DownloadModulePath` (the module
  addresses), and `IAsyncDisposable` on the signature pad (detaches the script and releases the module).

### Known limits (documented, not fixed here)
- `Chart`, `BarcodeScanner` and `OCR` still call script the host page must load (`Chart` is fixed in
  Web 2.5.0, above). `docs/ui-components.md` now says so instead of presenting them as ready.


## [Core 2.0.1 · Data 2.0.1 · Web 2.3.1 · Payments 1.3.1 · Tools 2.1.1] — 2026-11-27 — published 2026-11-28 — dependency refresh

No API or behaviour change in any package. Every dependency moves to the newest release inside its current
major version, and the generated-app package pins move with them.

### Changed
- **Microsoft.Extensions.* / ASP.NET Core** `10.0.9 → 10.0.15`; **Microsoft.IdentityModel.*** and
  `System.IdentityModel.Tokens.Jwt` `8.3.1 → 8.23.0`; **OpenTelemetry** `1.15/1.16 → 1.21.0`;
  **Microsoft.Data.SqlClient** `6.0.1 → 6.1.8`; **FluentUI** `4.14.3 → 4.14.5`; **Polly** `8.5.0 → 8.9.1`;
  **Microsoft.Extensions.Http.Resilience** `10.6.0 → 10.11.1`; **MailKit** `4.16.0 → 4.18.2`; **Markdig**
  `0.38.0 → 0.45.0`; **Dapper**, **Hangfire**, **Serilog**, **FluentValidation**, **QuestPDF**, **Twilio**,
  **ClosedXML**, **libphonenumber** to their latest patch/minor. Transitive pins raised to match:
  `Microsoft.IdentityModel.Protocols.OpenIdConnect 8.23.0`, `Microsoft.OpenApi 2.13.1`.
- **Tools**: the `asdamir new app` / `new mobile` package pins carry the same versions.
- Test-only: Testcontainers `4.17.0` (the SQL Server image is now named explicitly, the same image as
  before), Playwright `1.65.1`, xunit runner `3.1.5`, Test SDK `17.14.2`.

### Not changed, deliberately
- **System.CommandLine** stays on `2.0.0-beta4`: the stable `2.0.x` line is a different API and the CLI's
  exit-code contract is built on the old pipeline — a slice of its own.
- **Major versions** (bunit 2, FluentAssertions 8, FluentUI 5, MailKit 5, Markdig 1, SqlClient 7+,
  Serilog 10+, .NET 11) are not part of this refresh.

## [Tools 2.1.0] — 2026-11-27 — published

### Added
- **`asdamir secrets check-gateways`** — the gate between step 1 and step 2 of moving off the shared
  `Jwt:Key`. Read-only: for every active app in `dbo.Apps` (the control plane's own row skipped) it signs one
  two-minute token with the NEW private key (`--key-file`, never on the command line, never printed) and
  sends one GET to that app's Gateway, then prints `ACCEPTED` / `REFUSED` / `UNREACHABLE` / `INCONCLUSIVE`
  per app with the evidence. The probe is a user-shaped app token against `gateway/admin/audittrail?limit=1`:
  a trusted key is refused by authorization (`403`), an untrusted one by authentication (`401` naming the
  signature); any other answer — a `401` for issuer/audience/lifetime or for no stated reason, a `2xx`,
  a redirect, a `5xx` — is `INCONCLUSIVE`, never `REFUSED`. TLS validation is on unless
  `--allow-untrusted-certs` (development; prints a warning). Exit `0` only when every probed Gateway accepted;
  `1` when one did not or when no active app was found; `64` for usage errors and for a vault that cannot be
  read. Verified against real generated Gateways (`Category=E2E`).

### Changed
- **The migration procedure's step 1 now PINS the new public key** on each Gateway (`Jwt:PublicKeyPem`,
  beside `Jwt:Key` + `Jwt:AcceptLegacySymmetric=true`) instead of pointing it at `Jwt:JwksUrl`; the Gateway
  moves to the published key set at step 3 (`docs/secret-rotation.md`). Measured on a generated Gateway: a
  JWKS Gateway trusts only what AppManagement publishes, and AppManagement publishes the new key only once it
  signs with it — so before step 2 such a Gateway refuses the new key ("The signature key was not found"),
  and no check could tell "ready" from "not ready". Deployments already on `Jwt:JwksUrl` at step 1 are not
  broken (they pick the key up at the switch, one refused request each), but `check-gateways` reports them
  `REFUSED` until they pin.

### Changed
- **The generated `register_<app>.sql` registers the app as centrally managed** (`Apps.ReceivesSyncPush = 0`),
  so the control plane no longer pushes localization / configuration edits to a Gateway that has no
  receiver. Against a control-plane database that predates that column the step is skipped with a note.

## [Core 2.0.0 · Data 2.0.0 · Web 2.3.0 · Tools 2.0.0] — 2026-11-27 — published — the 2.0 line: strict tenancy · asymmetric token signing

Four packages move together: Data and Web read `ITenantContext.IsResolved`, which exists only in Core 2.0,
and the Tools templates generate apps against Core/Data 2.0. `Asdamir.Payments` is unchanged and stays at
`1.3.0`.

### Core — BREAKING: there is no default tenant any more
- **A missing tenant is refused instead of silently becoming `"default"`.** Three separate places produced
  that fallback — `ClaimsTenantResolver`, `HeaderTenantResolver` and the `ITenantContext` DI factory — and
  **no issuer ever stamped a tenant claim**, so every request of every app ran as one tenant while the code
  read as multi-tenant. Now: an authenticated request without a tenant → **403 `tenant.unresolved`**
  (`TenantNotResolvedException`); `AddMultiTenancy()` without `UseMultiTenancy()` → **500**
  `TenancyNotConfiguredException` on first tenant read; a non-HTTP scope gets an unresolved, settable context.
- New: `TenancyOptions.MissingTenant` (`Reject` default / `UseDefault` opt-out) + `DefaultTenantId`,
  `ITenantContext.IsResolved` (default interface member — existing implementations compile unchanged),
  `TenantIds.ClaimType` / `TenantIds.Single`, the two exceptions.
- `TenantContext.TenantId` **throws** when unset (it used to return `""`).
- `IJwtService.IssueTokens(..., tenantId:)` — a new optional parameter on both overloads; writes the signed
  `tid` claim, never defaults it. **Binary-breaking** for callers compiled against 1.x; source-compatible.
- `DefaultProblemDetailsMapper` maps `TenantNotResolvedException` to 403 (other domain exceptions stay 400).

### Data / Web — follow the contract
- `FeatureManager`, `AuthorizationCache`, `AuthorizationAuditService`, `AuditLoggingMiddleware`, the rate-limit
  key and `ApiStringLocalizer` treat the tenant as advisory and check `IsResolved`; where they tagged
  `"default"` for "no tenant" they now tag `"-"`. `AuditLoggingMiddleware` reads the `tid` claim (it read a
  `tenantId` claim nobody issues).

### Tools (templates)
- Free-mode `AuthController` stamps `tid`; both onboarding seeds add `error.tenant.unresolved` (tr/en/ru).
  **A generated app now needs Core 2.0** — until it is published, `Category=ScaffoldPublished` cannot pass.

### Core — asymmetric token signing (step 1 of 5: the primitives)
- `JwtKeyMaterial` — resolves signing and validation keys from `Jwt:*`: `Jwt:SigningKeyPem` (EC P-256
  private key → signs `ES256` with a `kid`), `Jwt:PublicKeyPem` (validate-only host), or `Jwt:Key` alone
  (`HS256`, unchanged). `ApplyTo(TokenValidationParameters)` sets the keys and pins `ValidAlgorithms`.
- `JwtService` signs `ES256` when `Jwt:SigningKeyPem` is set; with only `Jwt:Key` it behaves as before.
- With an asymmetric key configured, a token signed with `Jwt:Key` is **refused** unless
  `Jwt:AcceptLegacySymmetric=true` (migration window).
- **JWKS (step 2 of 5).** `JwtKeyMaterial.ExportJwks()` returns the issuer's public key set; a validator
  configured with **`Jwt:JwksUrl`** (https only) fetches and follows it — hourly, and on an unknown `kid`.
  The fallback to a previous key set is switched off, so a withdrawn key stops being trusted at the next
  fetch. Only public EC P-256 signature keys are taken from the document. `FromConfiguration` gains an
  optional `HttpClient`. New dependency: `Microsoft.IdentityModel.Protocols`.
- **Per-app service key (step 3 of 5).** `AppServiceKey` (`App:ServiceKeyPem`) is an app's own ES256 key
  for the `app-log` / `agent-audit-ingest` service tokens; both `Mint` methods gain an overload taking
  `SigningCredentials`, and `AppLogForwardOptions.ServiceKeyPem` / `AgentAuditOptions.ServiceKeyPem` make
  the sinks use it. An unreadable key never falls back to the shared key. `App:ServiceKeyPem` and
  `AgentAudit:ServiceKeyPem` join the keys a database config row cannot supply.
- **Rotation without a failed request, and the migration (step 5 of 5).**
  `Jwt:AdditionalPublicKeysPem` (up to four public keys beside `Jwt:SigningKeyPem` or `Jwt:PublicKeyPem`)
  lists further accepted keys; an issuer also publishes them in its key set, so the next key can be
  announced before anything is signed with it and the previous one kept until its tokens expire. Refused
  beside `Jwt:JwksUrl` or a symmetric-only key; a database config row cannot supply it.
- **`OrchestrationToken`** — the token a control plane presents to one managed app's `gateway/admin/*`:
  signed with the control plane's own key, under its own audience (`Jwt:OrchestrationAudience`),
  `token_use=orchestration`, bound to the target app's `app_code`. `IsFor(principal, appCode, audience)`
  is the check a Gateway makes. `Jwt:OrchestrationAudience` cannot be supplied by a database config row.
- **`[AllowWithoutTenant]`** (Core) — marks an endpoint that an authenticated caller with no tenant may
  reach. The tenant middleware lets such a request continue with an unresolved tenant instead of
  answering 403 `tenant.unresolved`; reading `TenantId` behind it still fails, and nothing is defaulted.
  Seen only when routing ran before `UseMultiTenancy()`. The generated Gateway's
  `gateway/admin/audittrail` carries it: the orchestration token has no `tid`, so without it strict
  tenancy refused every orchestration call.
- **Apps generated before this line still hold and trust the shared `Jwt:Key`** until they are migrated.
  The three-step procedure is in `docs/secret-rotation.md` → "Moving from the shared `Jwt:Key` to
  asymmetric signing". Do not set `Jwt:SigningKeyPem` on a control plane before every Gateway it serves
  has finished step 1.

### Tools
- **A commercial `asdamir new app` no longer uses a shared `Jwt:Key` (step 4 of 5).** The generated
  Gateway validates through `JwtKeyMaterial`: with no key configured it trusts the keys AppManagement
  publishes at `<AdminConsole:BaseUrl>/.well-known/jwks.json` (`Jwt:PublicKeyPem` pins one key instead;
  a `Jwt:Key`, if set, keeps the pre-2.0 mode). It holds no key that can mint a token.
- `new app` generates the app's own service key: the private half is written to the Gateway's
  user-secrets (`App:ServiceKeyPem`), the public half into `register_<app>.sql`, which registers it when
  the app has no key yet. The Gateway signs its central-log token with it. With `--no-secrets` no key is
  generated or registered, and log forwarding stays off until one is added.
- The "set `Jwt:Key` to match AppManagement's" step is gone from the printed next steps. **AppManagement
  must sign with `Jwt:SigningKeyPem`**: against a control plane still signing with a shared key, a newly
  generated commercial app logs in and then gets a 401 on every call.
- **The generated commercial Gateway accepts AppManagement's orchestration token.** It lists the
  orchestration audience beside the user audience and fails authentication for any `client_id` token
  that is not an orchestration token for this app; a user token must carry the user audience. Before
  this, nothing could authenticate to a generated app's `gateway/admin/*` (it never had a
  `client-token` endpoint).
- Free-mode apps are unchanged in behaviour (their own `Jwt:Key`), now read through `JwtKeyMaterial`.
- The generated app needs Core 2.0 (`JwtKeyMaterial`, `AppServiceKey`).
- `asdamir secrets new-signing-key [--out <dir>] [--force]` — generates the EC P-256 pair.

### Data
- `Jwt:SigningKeyPem`, `Jwt:PublicKeyPem`, `Jwt:JwksUrl` and `Jwt:AcceptLegacySymmetric` join the protected configuration
  keys: a database row cannot supply them.

### Upgrade order
Tenancy: issuer first (AppManagement, or the free-mode app's own `AuthController`), then the API. See
`docs/fundamentals/multi-tenancy.md` → "Upgrading from 1.x".
Signing keys: the reverse — every Gateway first, then AppManagement, then remove the shared key. See
`docs/secret-rotation.md` → "Moving from the shared `Jwt:Key` to asymmetric signing".

## [Core 1.10.0 · Data 1.6.0 · Web 2.2.0 · Payments 1.3.0 · Tools 1.9.0] — 2026-11-25 — published

A whole-tree review: security, correctness and generated-app fixes. All five packages move together.

### Build
- **A clean restore works again.** `System.Security.Cryptography.Xml` re-pinned `10.0.10 → 10.0.15` and a new
  transitive pin added for `System.Security.Cryptography.Pkcs` `10.0.15` (five NuGet advisories had turned every
  fresh `dotnet restore` — and every freshly generated app — into 39 errors). Same pins in the generated-app CPM
  template.

### Data
- **`AddDatabaseConfiguration` (behaviour change):** first load is synchronous; a failed reload keeps the
  last-known-good values (it used to replace them with an empty set); keys are case-insensitive; a DB row can no
  longer supply `Jwt:Key`, `Security:EncryptionKey`, `ConnectionStrings:*` or `Persistence:UseInMemory`. New scoped
  overload (`DatabaseConfigurationOptions.AppId`) and `AttachDatabaseConfigurationLogging`.
- Agent-audit sink: the in-flight batch is no longer lost at shutdown; a repeated `EventId` no longer stops delivery;
  outages no longer consume `MaxDeliveryAttempts`; the spool is replayed while running
  (`AgentAudit:SpoolReplayInterval`). *Changed:* `DropAndWarn` also drops at shutdown.
- Mail: a disconnect failure after a successful send no longer causes a duplicate e-mail. *Changed:*
  `SendBulkAsync` throws `BulkEmailSendException` when any recipient fails (it used to report success).
- `HangfireJobScheduler`: delayed jobs honour `AppQueue`; `RemoveRecurringAsync` applies the id prefix.

### Core
- Cron day-of-week `5-7`, `*/7`, `1,7` parse correctly. `GlobalExceptionMiddleware` no longer writes into a started
  response. `X-Correlation-Id` is accepted only as ≤64 chars of `[A-Za-z0-9._-]`. `WhiteListService` masks phone and
  e-mail in logs.

### Payments
- Paddle: a subscription is matched by subscription **or** transaction id and the real subscription id is persisted
  (a paid subscription used to stay `trialing`); `data.status` is honoured; a canceled subscription is terminal;
  refund amounts are rounded, not truncated. New `IBillingStore.ReleaseWebhookAsync` (default no-op).

### Web
- Security: CSV export neutralises formula cells; the rate-limit key is normalised (case / trailing slash) and a
  429 carries `Retry-After`; the localization client skips TLS validation only in Development, and logs it.
- `AsdamirGrid` ships its own export script and `AuthenticationGuard`'s script is actually served (both called JS
  the package did not ship). Error toasts are `role="alert"`; `AsdamirModal` closes on Escape.

### Tools (CLI + templates)
- **`audit verify-signatures` exited 0 on INVALID signatures**; now 1 (64 when the ledger cannot be read).
  `new entity` / `new page` / `add field` / `new feature` exit 1 when an attempted database step fails; `--apply`
  now requires a connection.
- **`db apply` no longer adopts another app's Gateway secret** (search bounded at `.sln`/`.git`) and prints its
  target first; concurrent runs are serialised, a script that leaves a transaction open is not journaled, `GO n`
  and `GO` inside comments/strings are handled.
- **`rollback <Name>` no longer drops framework tables** or tables it did not create; database steps run before
  files are deleted.
- *Breaking:* names must be ASCII identifiers; `double`/`float` fields and entity names colliding with framework
  tables are refused. `add field` writes an idempotent ALTER and prints what it did not update.
- audit-lint: AUD005 and AUD010 could never fire; AUD001/AUD002 missed initializers and target-typed `new()`.
- Templates: the Gateway rejects another app's token (`app_code`), wires `UseMultiTenancy`, registers the `auth`
  rate-limit policy in commercial mode and runs DTO validators; the Server refreshes its access token, keys sessions
  by session id and really signs out on idle timeout; `register_<app>.sql` aborts on the placeholder secret; pages
  compile for nullable fields; free-mode billing gets the paid-plan / one-trial / webhook-retry rules.

## [Web 2.1.1] — 2026-08-16 — published 2026-08-17

Two defects found while diagnosing a report that turned out **not** to be a product bug (a login screen's
input boxes looked missing in one particular viewer; the rendered DOM, geometry and styles were correct at
every width). Nothing was broken — these two were found on the way and are real.

### Fixed
- **`AsdamirTextInput` no longer emits an invalid `@oncompositionend` attribute into the DOM.**
  `oncompositionend` has **no `[EventHandler]`** in `Microsoft.AspNetCore.Components.Web` on .NET 10
  (unlike `onpaste`), so the Razor compiler emitted it as **literal markup** — the handler never ran, and
  the IME/CJK reconcile path the component documented was dead code. The paste/composition machinery is
  removed (its reconcile compared the bound value against itself and so could never detect a divergence):
  `@oninput` alone fires for typing, paste **and** IME commit, and the filtered value is committed on that
  same event so a rejected character never lingers in the field. `AsdamirNumberInput`'s empty `@onpaste`
  hook is gone too — a wired handler that did nothing cost a circuit round-trip per paste.
- **Interactive controls now meet WCAG 2.1 SC 1.4.11 (≥3:1) via the new `--asd-border-field` token.**
  Fields and buttons drew their boundary with the *decorative* `--asd-border-strong` — `#e3e8f1`, which is
  **1.23:1** on white, i.e. one rounding error away from invisible. Applied to `.asd-btn`, `.asd-input`,
  `.asd-grid-search`, `.asd-pager-input`, `.asd-pagebtn`, `AsdamirTextInput`, `AsdamirNumberInput`, the
  file dropzone, the signature pad and the FluentUI number-field part, with per-skin values for
  pixel/galaxy/luxe/retro/dark. Decorative borders (panels, cards, table rules, modals, toasts)
  deliberately keep `--asd-border-strong` — the two tokens are **not** interchangeable, and a skin that
  re-tones one must re-tone the other. See `docs/ui-components.md` → *Theming → Border tokens*.

**No API change** — this is a fix-only release; no public type was added, removed or renamed.

## [Unreleased] — 2026-08-09 — no package version moves

### Fixed: Archive Format v1 — the two places two conforming verifiers could still disagree

The format is published so third parties can implement it. Two questions could make two *conforming*
verifiers answer differently on the same bytes. **No archive's verdict changes**, and **no package version
moves** — the shipped C# verifier was already correct on both; what changed is the specification, the
independent Python fixture, and the tests.

- **§9.1 — a member that is PRESENT but not well-formed** (`"RowHash": "zzzz…"`, a 30-byte hash,
  `AuthorityKind: 256`) is now normatively a **format error**: the check that would have used the value never
  ran, so no verdict may be reported. The class is **counted** rather than gestured at — per row 7 hex,
  2 UUID and 8 integer members; in the manifest 3 hex and 1 UUID.
  **The honest part:** unlike the 2026-08-08 revision, this is not writing down settled behaviour — the page
  had left this **undefined**. Both existing implementations happened to agree, so agreement was luck rather
  than conformance, and a third could legitimately have read the silence the other way. The clarification
  banner says so in those words.
- **§9 step 4d — where the line-count check sits.** The page already said *last*; the Python fixture had it
  *first*. That is a real, measured divergence: on an archive breaking **both** the tombstone rule (4a) and
  the line count (4d), the two answered `BROKEN (3)` versus `FORMAT_ERROR (4)` — different bucket, different
  exit code, different reason, same bytes. No single-violation case could reveal it, which is why it survived.
  The fixture is corrected and the spec now states *why* the position matters.

**The shared cross-implementation matrix now collects EVERY divergence instead of stopping at the first** —
a matrix that aborts on case 3 hides cases 4–15, and the useful question is always *which inputs*, never
*whether any*. On a synthetic break it reports **3 of 15 cases disagreed**, by name.

### Fixed: the console login accepted app end-users, and AUD017 could not see C#

**The console is operator-pool only now.** `dbo.User_GetAuthByEmail` filtered on `Email` + `IsActive` and
nothing else, so an app END-USER with a valid password could obtain a console token. It was harmless only
because of an empty intersection — the console has 4 policies and 14 UI checks, and no code in common with
anything an app role grants — which is a fact about today's policy list, not a property of the design.

**The check is at the CALL SITE, not in the resolver, and that distinction was paid for.** The first attempt
put the predicate in `dbo.User_GetAuthByEmail`; an existing integration test failed within minutes, because
that proc is shared with app login and app change-password. Filtering it would have locked **every end-user
out of their own application** — a worse defect than the one being fixed, introduced while fixing it. A
shared resolver answers *who is this?*; only the console answers *may they sign in here?*.

**And the predicate is not `AppId IS NULL`, though that is what the model says.** `dbo.Users.AppId` carries a
DEFAULT of the SelfApp GUID, so the bootstrap operator — seeded without an AppId — landed on SelfApp.
Measured before writing it: **0 users at `AppId IS NULL`**, and the platform owner at SelfApp holding 41
console refresh tokens. A literal filter would have denied every console login including the only account
able to undo it. Both failure modes are pinned: reverting the filter turns the app-user test red, the literal
version turns the owner test red.

**AUD017 now reads `.cs`.** The ban on pattern-based permission grants was built in SQL and left absent in
C#, so the in-memory stores kept doing precisely what it forbids —
`catalogue.Where(p => p.EndsWith(".read"))` — and when the ledger permission was added it joined `AppAdmin`
**silently and retroactively**, a grant the real database has never held. *A gate built in one language and
absent in another is not a gate.* Extending it found a **second, latent** instance no test had reached; both
are explicit lists now.

The check is deliberately narrow — a LINQ predicate over a receiver named permission/catalogue/grant —
because flagging every `EndsWith` would catch file paths and culture codes, and noise gets suppressed. Its
**first version reported zero findings on a tree with two real violations** (a regex that forbade the keyword
at the start of an identifier, so `Permissions.Where(...)` never matched). A scan that finds nothing is the
one to distrust first.

### Added: a read-only **Auditor** role — the ledger is no longer visible only to its own subject

Until now `ent.agentaudit.read` / `.verify` / `.fold` belonged to **SuperAdmin alone**. That was a deliberate
interim position, not the end state: SuperAdmin is the widest authority on the platform and therefore *the
actor most in need of auditing*. An audit trail only its own subject can read is the classic failure shape.
The previous release made this argument outward — *if verification depends on the closed component, assurance
collapses to trusting the vendor* — and this is the same argument turned inward.

`AsdamirVault_132` adds an **`Auditor`** role holding `read` + `verify` and **deliberately not `fold`**:
folding is the one irreversible operation, and the party auditing must not be able to destroy what it audits.

**SuperAdmin is untouched, on purpose.** The aim is to ADD a second pair of eyes, not to remove the first —
real separation of duties on the destructive operation arrives when fold requires two signatures. Restricting
reads in the meantime would cost the platform owner visibility and buy little.

**Scope: the role is app-scoped, its READ is not.** An auditor who can see only one application audits
nothing, so the ledger endpoints are cross-app by construction. That deviation is contained and asserted —
the negative test set checks the app registry, the user directory, role administration, app configuration and
localization **one surface at a time**, because a single "cannot do admin things" assertion would pass while
one specific endpoint stood open.

**The fold panel is now gated before it renders.** It used to draw the whole form for everyone and reveal the
refusal only after the operator filled it in and pressed the button — a 403 turned into a message. Hiding a
control is a courtesy and never the control: the API policy refuses regardless, which is asserted with a real
token, not against the screen.

**The honesty boundary is in the docs, in those words: this is access control, not evidence.** A role answers
*who may look*; whether what they see is true comes from the hash chain and from independent verification.
Granting a read permission to a second person adds a witness, not integrity.

### Fixed: operator logins resolved role codes but never permissions — 87 grants authorized nothing

Every API policy authorizes on a permission code (`RequireClaim("perm", "ent.agentaudit.read")`), while the
operator login stamped only **role codes** (`"Admin"`, `"AppAdmin"`). A role code can never satisfy such a
policy, so every `dbo.RolePermissions` row belonging to an operator role was **inert**: the seed looked right,
the AUD016 gate looked right, and the request 403'd silently. **`AsdamirVault_125` had fixed exactly this for
the app-login token — its own header says so — and stopped at `AppAuthController`.** `AsdamirVault_131`
carries the same decision to the console.

**Measured on the live vault, before and after.** Of 120 grant rows, 33 belong to app roles and were already
live; the other **87** (SuperAdmin 77, AppAdmin 10) sit on the SelfApp and are held only by a user who
short-circuits to a hardcoded catalogue. After the fix **no API policy and no UI check comes alive** — both
intersections are empty, checked per user — so this unblocks future operator roles without widening anything
today. Those 87 rows are now **dormant rather than dead**: assign that role to a non-super operator and they
really do grant.

**The in-memory mirror was wrong in the OPPOSITE direction**, which is why neither could catch the other: it
returned the permissions and no role code, while the real store returned the role code and no permissions. A
policy on a role code worked in production and failed under `UseInMemory`; one on a permission code did the
reverse. Both are aligned, and a test that had **pinned the divergence** is corrected.

**One more, found by a new test on its first run:** the in-memory `AppAdmin` grant was the pattern
`catalogue.Where(p => p.EndsWith(".read"))` — a wildcard grant in C#. When the ledger permission was added it
silently joined that role, which the real database never did. That is AUD017's rationale playing out where
the SQL gate cannot see; the grant is now an explicit list mirroring the ten rows the database actually holds.

### Fixed: the last three hand-written version claims — two generated, one deleted

The sweep the previous slice reported is now closed, and the decisions differ by file because the files do.

- **The public `README.md` was wrong in public.** Its first screen said `Asdamir.Core 1.6.0`,
  `Data 1.4.0`, `Web 2.0.1`, `Tools 1.4.5` while nuget served **`1.8.0`, `1.5.0`, `2.1.0`, `1.7.0`**. It is
  now a generated region like the CHANGELOG's — but rendered **inline**, because a README opens with a
  sentence and dropping a markdown table there would be worse than the drift it fixes. One source, two
  presentations; never two sources.
- **`CLAUDE.md`'s version sentence is DELETED, not corrected.** It had drifted six releases. A rule document
  that restates the fact it points at is one more copy to get wrong, so it now points and stops.
- **The dead `Asdamir.*` pins are DELETED from entframework and the public tree.** Measured: entframework
  resolves the open core through the `Exists()` `ProjectReference` branch, and the public tree has no
  `Asdamir.*` `PackageReference` at all — so those four `PackageVersion` entries were read by nobody and
  wrong by four releases. **Deleting is better than syncing**: under Central Package Management a
  `PackageReference` with no `PackageVersion` fails the build with `NU1010`, so a silent wrong number becomes
  a loud error. The commercial repo keeps its pins — it genuinely restores from them — and `verify-mirror`
  now compares them to the same manifest.

**A hole surfaced while proving the new gate could go red**, which is the entire reason for doing that: with
the README's region *edited* the gate failed correctly, but with the region *deleted* it PASSED — the
"no region" case was skipped so entframework's own README (which legitimately makes no version claim) would
not error. Closed: absence is a hard failure whenever `--root` names a mirror.

### Fixed: the last hand-written version claim is generated

The public repo's `CHANGELOG.md` opened with a hand-typed *"Current published state (nuget.org): …"* — after
`published-versions.json` and the `PublishedVersions` gate, the one version claim left in the project that
derived from nothing and was compared to nothing. **It was three releases stale.**

`packaging/sync-published-versions.sh` gained **`--root <dir>`**, so it generates into a mirror clone from
this repo's manifest (the mirror never carries its own copy of the truth), and `packaging/verify-mirror.sh`
runs `--check` for the public target. A stale block, or a deleted one, fails before the push — both proven.

**The sweep it asked for found three more**, reported and deliberately **not** fixed: the public `README.md`
states versions three to four releases stale on its first screen; `CLAUDE.md` states a set six releases
stale; and `Directory.Packages.props` disagrees across all three repos — though measurement shows only the
commercial copy is ever read, and that one is current. See the roadmap.

## [Tools 1.7.0] — 2026-08-09 — *pending publish*

### Fixed: `new app` with no name wrote a whole application and exited `0`

The name prompt fell back to the placeholder `GeneratedApp` when no console was attached. So
`asdamir new app` in a script, a CI step or a pipeline **scaffolded a complete 67-file, 364 KB application
into the current directory and exited `0`**, as though that had been asked for. `--yes` did the same, which
is worse: it is documented as *"accept every default"*, and a placeholder is not a default.

A missing app name is now a **usage error (`64`) and nothing is written**. `--yes` still accepts every real
default — the projects derive from the name, the database from the name, the SQL host from `localhost` — but
the name derives from nothing, so there is nothing to accept on the user's behalf.

**A mistyped option in the name position is now reported as one.** `asdamir new app --bogus` hands `--bogus`
to the command as the *name*. The exit code was already correct (`-` is not an uppercase letter, so the
PascalCase check rejected it), but the message blamed the user's capitalisation for what was a typo'd flag —
the harder of the two mistakes to spot, and the reader was sent to inspect a name that was never the problem.
One implementation now serves all seven commands that take a name; there were seven copies of the check.

**The last eight `Environment.Exit` calls are gone.** They killed the process from inside a handler, skipping
the rest of the invocation pipeline — which is what had kept these commands outside the contract test: its
first run *aborted the whole test session* instead of failing. They return exit codes now.

**Measured, then fixed, in that order.** The other file-writing commands — `new entity`, `new page`,
`new feature`, `add field`, `new mobile`, `new module`, `rollback` — were probed in a sandbox with a
before/after directory comparison for every usage error. All were already correct on both exit code and side
effects; only their message was improved. **One earlier claim of mine was wrong and is corrected here:**
`asdamir rollback Invoice --yse` does *not* fall through to the confirmation prompt of a destructive command.
It exits `64` and does nothing — `1.6.0`'s contract already covered it. It had been reported as a risk
without being measured.

**Enforcement — `ScaffoldSideEffectTests`**: 16 usage errors across 8 file-writing commands, each in its own
temporary directory, asserting the exit code **and** that the directory is unchanged, plus a positive case
(a valid invocation still scaffolds) and a pin that the placeholder never becomes a real app name. Reverting
the required-name fix turns **3** red; reverting the flag-detection **message** turns **3** red — that second
one is a message-only guarantee with its own test precisely because it changes no exit code, and an
improvement with no gate silently disappears. `CliExitCodeContractTests` now covers **17 commands × 7 shapes**.

`3` is documented as a **result**, not a usage error: a scaffolding command exits `3` when it refuses to
write into a non-empty target. The invocation was fine; the command examined the target and declined.

## [Tools 1.6.0] — 2026-08-09

### Fixed: a mistyped flag was indistinguishable from a failing gate — CLI-wide this time

`1.5.1` fixed this leak in `verify-archive` and left the other eight commands **unmeasured**. Measuring them
found the identical defect in **every one**, plus two crashes. "Unmeasured" is not "fine" — that assumption
was made three times in this phase and was wrong all three times.

**What was actually happening.** Usage errors that `System.CommandLine` answers *before* a handler runs
leaked into each command's RESULT band:

| Invocation | before | which the docs define as | now |
|---|---:|---|---:|
| `audit lint --pth src` (one transposed letter) | `1` | **"findings — fails the build"** | `64` |
| any gate: required option omitted / no value / stray argument / unknown alias | `1` | **"findings"** | `64` |
| `--version` on any subcommand | `1` | **"findings"** | `64` |
| `--help` on any command | `0` | **"clean"** (for `verify-archive`, **"VERIFIED"**) | `64` |
| `audit seeds --path ""`, `audit permissions --path ""` | `1` + **stack trace** | crash | `64` + one line |
| `db apply` from the wrong directory | + **stack trace** | crash | `64` + one line |
| every handler-raised bad argument (52 sites) | `2` | bad args | `64` |

So a typo in a CI script reported a **failing lint**, and `--help` reported a **clean gate**.

**One usage code for the whole CLI: `64` (`EX_USAGE`).** `2` — the previous house convention — could not be
it: in `verify-archive` `2` is a verdict (`DIGEST_MISMATCH`), so the choice was `64` everywhere or
"`2` except one command", and a rule with an exception is the kind that gets misremembered. A new `70`
(`EX_SOFTWARE`) marks an unexpected internal failure, so "the tool broke" is never reported as "you typed it
wrong". **Stack traces are gone from user-facing failures** — in an audit tool they leak absolute paths and
internals nobody asked for, and they read as a broken product when the cause was a bad argument.

**The rule is positive, not a blacklist:** a result code is possible only when a command handler produced it;
everything else is a usage error by construction. An enumerated list of today's parser errors goes blind the
moment the parser grows a new pre-handler outcome — which is exactly how the previous version went blind.

**`docs/cli.md` states the contract normatively, in one place**, with a before/after table for anyone pinned
to an older version. `audit lint` — the most-run gate in the repository — had **no documented exit codes at
all**; it has them now, and they were written as what the command *should* do, then the code was made to
match. Documenting the old behaviour would have made the defect official.

**Enforcement — `CliExitCodeContractTests`**, driving the real parse-and-invoke path over
**9 commands × 8 invocation shapes**. Its scope comes from a list, so covering a new command is one row.
Reverting the normalization turns **70 of 76** cases red; reverting only the crash handling turns **5** red,
naming both commands. The pre-existing per-command suites could not have caught any of this: they call
handlers, and these invocations never reach one.

**Also fixed, because it made the contract unenforceable:** four gates called `Environment.Exit` inside their
handlers. That skips the rest of the invocation pipeline and kills the process — the first run of the new
test *aborted the entire test session* instead of failing. They now set the invocation's exit code. Four
file-writing commands still use `Environment.Exit`; they are the next slice's scope and are listed in the
roadmap rather than left implicit.

## [Tools 1.5.1] — 2026-08-08

### Fixed: a mistyped command line exited `1`, and `1` means "the archive is intact"

`verify-archive` promises that exit codes `0`–`4` are claims about an archive and that a bad invocation stays
outside that band, on `64` — *"so 'invoked wrongly' can never be read as 'judged'"*. In `1.5.0` that held only
for the usage errors the **handler** raises. Everything `System.CommandLine` answers **before** the handler
runs leaked into the band:

| Invocation | `1.5.0` | means | `1.5.1` |
|---|---:|---|---:|
| `--pth ./segment.zip` (a typo) | `1` | `INTERNALLY_CONSISTENT` | `64` |
| `--path ./segment.zip --bogus` | `1` | `INTERNALLY_CONSISTENT` | `64` |
| `--path` omitted, or given with no value | `1` | `INTERNALLY_CONSISTENT` | `64` |
| a stray positional argument | `1` | `INTERNALLY_CONSISTENT` | `64` |
| `--help`, `-h`, `--version` | `0` | **`VERIFIED`** | `64` |

So `asdamir audit verify-archive --pth ./segment.zip` — one transposed letter — made a third party's audit
script log *"the archive has not been altered"* for a command that never opened it. `--help` returning `0` was
worse: `0` is the strongest claim the tool can make.

**Help and version are deliberately included**, against the usual convention that `--help` exits `0`. On this
command `0` does not mean *the program ran*; it means *this archive is unaltered and anchored to the ledger it
claims to come from*. Help cannot borrow that code. Nothing else in the CLI changes — the rule is scoped to
`verify-archive`, where the exit code is evidence.

**The check is positive, not a blacklist**: the handler is the only thing that may hand out a `0`–`4`, so
anything that did not reach it is a usage error by construction. A future parser that invents a new
pre-handler outcome is covered already — enumerating today's cases is precisely how the original went blind.

**Why the tests were green.** `VerifyArchiveCommandTests` asserts `64` for every usage error *the handler
produces*, and it passed on every one. It could not reach the others: they are answered before any handler
runs, so a test that calls the handler cannot see them. The new `VerifyArchiveExitCodeBandTests` drives
`Program.RunAsync` — the real parse-and-invoke path — over twelve measured invocation shapes, asserts the band
invariant directly, and pins both that a real archive still gets a real verdict and that a sibling command
keeps its own codes. Reverting the fix turns **11 of its 16** cases red.

**One near-miss worth recording**, because it was caught by measurement and not by review: the first attempt
replaced `root.InvokeAsync(args)` with `root.Parse(args)` + `parseResult.InvokeAsync()`. Those look equivalent
and are not — the second runs **without the default middleware**, so parse errors stop short-circuiting. The
handler then ran on malformed input (printing a genuine verdict for a mistyped line), crashed with an
unhandled exception on a valueless option (exit `134`), and — the serious one — turned `audit lint --bogus`
from an error into *"0 files scanned"*, exit `0`: **a build gate silently green**. The shipped fix keeps
`CommandLineBuilder(root).UseDefaults()` and normalizes afterwards; a test now pins the sibling command.

**Documentation**: `docs/cli.md` states the contract **normatively and exhaustively** in one place — these
values and no others — including the `1.5.0` caveat for anyone pinned to it. The archive format, its
semantics and the four verdicts are **unchanged**; nothing published in `1.5.0` reports a wrong verdict, it is
only more forgiving of a typo than it claims to be.

## [Core 1.8.0 · Tools 1.5.0] — 2026-08-08

### Added — you can now verify a folded archive yourself, offline

`Core 1.7.0` published the *specification* so that anyone could write an independent verifier. This
release ships one — **in the open core**, so running it costs nothing and requires nothing.

Until now the authoritative canonical verifier was `internal` to the commercial control plane. In an audit
product that is a contradiction: **if the only thing able to check the archive is the closed component that
produced it, the assurance collapses to "trust the vendor"** — a system's own clean report about itself is
not audit evidence.

- **[Archive Format v1](docs/fundamentals/agent-audit-archive-format-v1.md) is frozen and published.** A
  folded segment is a **ZIP** holding `manifest.json` + `segment.ndjson`: twelve manifest members, flat
  NDJSON lines, lowercase hex throughout, dense ascending `SeqNo`. Normative and complete — the format, not
  our implementation of it, is what a third party has to agree with.
- **New public API in `Asdamir.Core`** (additive; nothing removed or renamed): `IAgentActionCanonicalizer`,
  `AgentActionCanonicalizer` (was `internal`), `AgentLedgerArchiveVerifier`, `ArchiveVerificationResult`,
  `ArchiveVerificationStatus`, `AgentLedgerArchiveManifest`, `AgentLedgerArchiveRow`. **Core `1.7.0 → 1.8.0`.**
- **New CLI command** — `asdamir audit verify-archive --path <dir|zip> [--expected-digest <hex>] [--json]`.
  **Tools `1.4.6 → 1.5.0`.** No network, no database, no AppManagement, no licence; a test proves it by
  running the real tool from an empty directory with every proxy variable pointed at a dead port.
- **One implementation, not two.** The commercial tier's verifier is now a thin DTO adapter over this public
  Core type. Two copies of a frozen hash contract would not fail a build if they drifted — they would report
  an intact archive as broken, in the very tool a third party runs to check us.

**The honesty rule is enforced in code, not documented and hoped for.** An archive can attest to two
different things, and one tick for both would be a lie:

| Result | Exit | What it proves |
|---|---:|---|
| `VERIFIED` | 0 | not altered **and** anchored to the ledger it claims to come from |
| `INTERNALLY_CONSISTENT` | 1 | not altered — **UNANCHORED**, and it says so instead of showing green |
| `DIGEST_MISMATCH` | 2 | internally sound, but not that segment |
| `BROKEN` | 3 | a check failed, naming the offending `SeqNo` |
| *(format error)* | 4 | not a v1 archive — **no check ran**, so no verdict is reported |

Anchoring needs the `FoldSegmentDigest` recorded on the tombstone in the live ledger, passed as
`--expected-digest`. The `SegmentDigest` **inside** the manifest is not an anchor: it is derived from the
rows it accompanies, so whoever rewrites the rows recomputes it. The specification says so in its own
assurance-boundary section, and the tool refuses to blur it.

The verifier **re-derives**; it never re-hashes what it was handed. Each row carries the canonical prefix
that was hashed when it was written, and the verifier rebuilds that prefix **from the row's own columns**
before comparing — hashing the stored prefix would be circular, and someone who edited a projection column
while leaving prefix and hash alone would pass.

**Conformance is proven against an implementation that shares no code with ours.** A Python fixture written
from the published specification checks the real export, and a ten-case tamper matrix proves each check can
go RED, every case naming its position. Exit codes `0`–`4` are identical in both, so a script wired to one
behaves the same against the other.

Two places where two *conforming* implementations could still disagree are known and written down rather
than quietly left: a required member that is present but **not decodable** (a malformed hex hash, an
out-of-range enum), and the order in which the line-count and tombstone rules are applied. Both are
tracked, and both will land with the conformance cases that pin them — a clarification without a test is
how a specification drifts.

## [Core 1.7.0 · Data 1.5.0] — 2026-08-02

### Added — agent-audit primitives: recording what an AI agent did, in a checkable form

Ordinary audit logging answers *"what happened?"*. This answers *"can you show that this record has not
changed since it was written?"* — every record joins a SHA-256 hash chain, so changing, deleting, reordering
or inserting a row breaks the chain from that point on and verification reports the exact position.

- **`Asdamir.Core.AgentAudit`** (Core `1.6.0 → 1.7.0`, additive): `IAgentActionAuditor`, `AgentActionRecord`,
  `AgentAuthorityKind`, `AgentActionDecision`, `AgentActionOutcome`, `AgentAuditOptions` (with a nested
  `SinkFailureMode`) and `AgentAuditServiceToken`. The canonicalizer and the record validator are deliberately
  **internal** — the byte layout they produce is a frozen hash contract, not an API to program against.
- **`Asdamir.Data.AgentAudit.AgentAuditServiceCollectionExtensions.AddAgentAudit(...)`** (Data
  `1.4.0 → 1.5.0`, additive): the client sink — bounded queue, batched delivery, exponential backoff, and a
  **spool** so a control plane that is down does not silently lose records. A **permanent** rejection is moved
  to a separate dead-letter file with a persistent (not warn-once) alarm rather than retried forever; an
  **unknown** delivery status is treated as transient and only dead-lettered after the retry cap, because
  discarding what a newer server considered retryable is a silent audit gap.
- **The specification is published, not just the code**:
  [Canonicalization v1](docs/fundamentals/agent-audit-canonicalization-v1.md) — the frozen wire format (field
  order, byte encodings, the hash chain, the tombstone exception, the verification algorithm) plus
  [golden vectors](docs/fundamentals/agent-audit-golden-vectors-v1.json), so **anyone can write an independent
  verifier** in any language, offline. That is deliberate: if the only thing that can verify the ledger is the
  closed component being audited, the assurance collapses to *"trust the vendor"*.
- **Be precise about the guarantee.** Tamper-**evident**, not tamper-proof: a database owner can disable a
  trigger and edit a row — what they cannot do is make the chain agree afterwards. And it does **not** prove
  *who* acted: `AgentId` / `OnBehalfOfUserId` are the application's assertion, recorded immutably. The assurance
  level is *"application assertion + tamper-evident record"*, not *"the agent cryptographically proved its own
  identity"*. Per-agent cryptographic identity is a later phase; the signature columns are reserved and stay
  `NULL`.
- Verification is **two-layer and only one layer is authoritative**: the in-database check is PARTIAL by
  construction (it can only re-hash the body it stored), and the canonical verifier — which re-derives each
  record from its own columns — is the authority. The verdict is three-valued: `Valid` / `Degraded` / `Broken`,
  and **`Degraded` is never rendered as success**.
- The ledger itself, its verification/fold procedures and the operator screen are part of the **commercial
  control plane**, not of the open core; the open core is the contract, the client sink and the published spec.

## [Tools 1.4.6] — 2026-08-01

### Fixed — three ways a gate could be GREEN while the thing it guards was broken

The audit gates read SQL as **text**, so each new spelling blinded them. Two real blind spots were found and
fixed, and a third rule was added to stop the pattern repeating by constraining the input instead of forever
teaching the scanner.

- **AUD016 could be silently green.** Seeded permission codes were extracted with a plain string-literal regex
  over the raw file, so **one unpaired apostrophe in a comment** (`catalogue's`) shifted literal pairing for the
  rest of the file. The loud half is a false positive; the dangerous half is that comment prose could parse as a
  seeded permission, letting a policy that no seed satisfies pass the gate — a guaranteed 403 on a green build.
  Now lexed properly (comments stripped, `''` treated as an escape).
- **AUD015 was blind to every seed written through an upsert procedure** — 276 seeded keys across 20 migrations
  were read as "never seeded". All three procedure spellings are now recognised.
- **AUD019 (new)** — *an in-memory mirror does not substitute for a SQL seed*: a key mirrored into the
  in-memory seed but missing from the SQL migration (or short a culture) used to pass while production rendered
  the raw key. Its honest scope: **statically resolved keys only**.
- **AUD018 (new)** — a localization seed has exactly **one** approved spelling; **AUD017 (new)** — a permission
  grant must be an explicit name list, never a `LIKE` pattern (a wildcard grant is unlistable in principle: it
  confers whatever the catalogue happens to hold, and grants nothing to codes that do not match). Both are
  enforced by `asdamir audit seeds`, with a reviewed, commented grandfather allowlist instead of an inline
  suppression.

## [Web 2.1.0] — 2026-07-28

### FluentUI-isolation facades, batch 2 — caller-side component isolation is closed (11 new components)

Follows the batch-1 facades (theme/providers/spinner/button/notification/search + the `AsdamirTextInput` /
`AsdamirNumberInput<T>` inputs). This batch puts **every remaining FluentUI component the calling code used**
behind an Asdamir facade, so a future FluentUI major is a handful of facade files, not a whole-tree edit.
All additive (no removals); pure refactor on the v4 tree — the rendered behaviour is byte-for-byte the former
FluentUI behaviour. New components (native HTML + the shared `.asd-*` design tokens, **zero** FluentUI
dependency in the calling code):

- **`AsdamirSelect<TOption>`** — native `<select>` (replaces `FluentSelect`); generic item type but a **fixed
  `string` `Value` surface** so v5's now-generic Select API can't leak; `OptionText`/`OptionValue`, `@bind-Value`.
- **`AsdamirTextArea`** — native `<textarea>` (`InputBase<string?>`, `Rows`, `MaxLength`).
- **`AsdamirSwitch`** — accessible `role="switch"` toggle; **`AsdamirCheckbox`** — native checkbox (`Indeterminate`).
- **`AsdamirDatePicker`** — native `<input type="date">`; `DateTime?` `@bind-Value`, fixed ISO on the wire.
- **`AsdamirRadioGroup` + `AsdamirRadio`** — native radios sharing one group `name` via a cascading context.
- **`AsdamirStack`** — flex layout with its own orientation/alignment enums (no FluentUI enum leak);
  **`AsdamirMessageBar`** (`Intent`), **`AsdamirLabel`** (`Typo` → semantic `h1..h6`/`p`/`span`),
  **`AsdamirSpacer`**, **`AsdamirAnchor`** (`Appearance` → `.asd-btn` variants).

The framework's own security dialogs (forgot/reset-password, session-warning, access-denied) moved to
`AsdamirModal` + inline-SVG icons, and the consuming pages shed their now-dead `@using Microsoft.FluentUI`.
**Caller-side raw `<Fluent*>` component usage is now 0** (100% component isolation); the only remaining
FluentUI reference is the required `AddFluentUIComponents()` DI + package the facade toast/dialog services wrap.

## [Web 2.0.2] — 2026-07-27

### Additive — `Required` + `Class` on `AsdamirTextInput` / `AsdamirNumberInput<T>`

Two additive parameters bringing the isolation inputs to full parity with the `FluentTextField` /
`FluentNumberField` fields they replace: **`Required`** (renders the label asterisk + native
`required`/`aria-required`) and **`Class`** (extra CSS class on the field root, for width/layout). No breaking
change — existing bindings are unaffected.

## [Web 2.0.1] — 2026-07-27

### Fix — restore the input components that 2.0.0 accidentally dropped

`2.0.0` shipped **without** `AsdamirTextInput` / `AsdamirNumberInput<T>` (it branched before the `1.6.0`
input-components work had merged) — a regression against `1.6.0`. `2.0.1` brings them back, so Web `2.0.1`
has **both** the FluentUI-isolation facades (2.0.0) **and** the input components (1.6.0). Consumers on
`2.0.0` should move to `2.0.1`; no API change beyond the components reappearing.

## [Web 2.0.0] — 2026-07-27 — ⚠️ DEFECTIVE, superseded by 2.0.1

> **Do not use `2.0.0`.** It shipped **without** the `AsdamirTextInput` / `AsdamirNumberInput<T>` input
> components that `1.6.0` had added, so a consumer moving `1.6.0 → 2.0.0` silently **lost** them (the DLL
> of the published `2.0.0` has the facades but not the input types; `2.0.1` has both). Use **`2.0.1`** or
> later. `2.0.0` is being unlisted on nuget.org.

### FluentUI isolation facades — callers no longer reference `Microsoft.FluentUI.*`

New `Asdamir.Web/UI/Components` facades wrap FluentUI so calling code (AppManagement pages/layouts and
every generated app) stays off `Microsoft.FluentUI.*`. When FluentUI ships a breaking major, the change
is a handful of facade files, not the whole tree.

- **`AsdamirThemeProvider`** — wraps `FluentDesignTheme` (skin→accent map + light/dark). `AppTheme.razor`
  + `ServerAppTheme.sbn` now just render `<AsdamirThemeProvider />`.
- **`AsdamirAppProviders`** — the four overlay providers (toast/dialog/tooltip/message-bar) behind one
  opt-out-per-provider component.
- **`IAsdamirToastService` / `IAsdamirDialogService`** — Asdamir-owned toast/dialog services over FluentUI's
  `IToastService` / `IDialogService` (registered by `AddUIServices()`).
- **`AsdamirSpinner`** — wraps `FluentProgressRing`; all 25 loading placeholders migrated.
- **`AsdamirButton`** is now the only button — the last 19 raw `<FluentButton>` usages migrated; it gained a
  `Loading` parameter mirroring `FluentButton.Loading`.
- **`FluentSearch`** (removed in v5) — the single generated-CRUD-page search box (`Page.sbn`) is now a native
  `<input type="search" class="asd-input">` (a facade would be overkill for one call site); the generated
  CRUD page is now FluentUI-free (its `@using Microsoft.FluentUI` dropped).

### ⚠️ BREAKING — notification service renamed

`Asdamir.Web.UI.Services.INotificationService` / `NotificationService` are renamed to
**`IAsdamirNotificationService`** / **`AsdamirNotificationService`**. This resolves the `CS0104` ambiguity
with FluentUI v5's same-named `INotificationService`, and is why this is a **MAJOR** bump (Web `1.5.3` → `2.0.0`).

**Migration:** rename every `@inject` / DI registration / type reference:

```diff
- @inject Asdamir.Web.UI.Services.INotificationService Notify
+ @inject Asdamir.Web.UI.Services.IAsdamirNotificationService Notify

- services.AddScoped<INotificationService, NotificationService>();   // (AddUIServices already does this)
+ services.AddScoped<IAsdamirNotificationService, AsdamirNotificationService>();
```

The API surface (methods, events, `NotificationOptions`, the `Notification*Request` records, the enums) is
otherwise unchanged — only the interface + implementation-class names changed. `<AsdamirNotificationHost />`
and `AddUIServices()` are updated internally; apps that only use the host + `@inject` need just the rename.

## [Web 1.6.0] — 2026-07-26

### FluentUI-isolation input components — `AsdamirTextInput` + `AsdamirNumberInput<T>`

Two new framework UI components in `Asdamir.Web/UI/Components`, the first of the FluentUI-**isolation**
front: a native `<input>` styled with the shared `--asd-*` / Fluent-2 design tokens, with **zero**
`Microsoft.FluentUI.*` dependency. Consumer code (generated apps, AppManagement) can bind to a framework
field without taking a dependency on the FluentUI component API, so the FluentUI surface can evolve behind
the framework boundary. Both derive from `InputBase<TValue>`, so `Value`/`ValueChanged`/`ValueExpression`
flow through the ambient `EditContext` and DataAnnotations validation works with no extra wiring. No JS
interop.

- **`AsdamirTextInput`** — `MaxLength` (native + component clamp), a caller-supplied `AllowedCharacter`
  predicate applied to **typing AND paste/IME**, `InputType` (text/password/email/tel/search/url; a non-text
  type throws), `Disabled`/`ReadOnly`, `Immediate`, `@attributes` splat.
- **`AsdamirNumberInput<TValue>`** — `TValue` constrained to `decimal`/`int`/`long` (`double`/`float`
  rejected at runtime, since binary floating point can't represent decimal money exactly). Uses
  `type="text"` + `inputmode="decimal"` (NOT `type="number"`, which reinterprets the separator per browser
  locale, ignores `maxlength`, and lets the wheel change the value) with a **culture-aware** parse/format
  (decimal separator from `CultureInfo.CurrentCulture`, group separator tolerated on parse),
  `MidpointRounding.ToEven`, `Decimals`/`Min`/`Max`/`AllowNegative`/`MaxIntegerDigits`, wheel neutralized via
  `@onwheel:preventDefault`, caret stable while typing (re-format only on commit).

Accessibility: `<label for>`, `aria-invalid` + `aria-describedby` → a `role="alert"` message. User-facing
text (`Label`/`Placeholder`) is an English-defaulted parameter — the caller passes `@L["…"]` in. 29 new
bUnit tests (value binding, EditContext/DataAnnotations, typing + paste filters, tr-TR↔en-US culture
round-trip, ToEven rounding, bounds, wheel-safety, `double`/`float` rejection). No new business rule; existing
`FluentTextField`/`FluentNumberField` usages are not migrated (a later increment).

## [Core 1.6.0 · Data 1.4.0 · Tools 1.4.5] — 2026-07-26

### Added — central error visibility for generated apps (the AppLog forward sink)

A scaffolded Gateway now wires **three Serilog sinks** — Console + File (local) + a new **`AppLogForwardSink`**
(`Asdamir.Data.Logging`) that forwards **Warning+** events to the control plane's authenticated ingest
endpoint (`POST api/admin/applogs/ingest`). Before this, a generated Gateway had **no Serilog at all** — no
local file log and nothing central, so every Gateway `500` was invisible in central error monitoring.

- The ingest endpoint resolves the app's id **from the Gateway's `app-log` service token — never from the
  request body**, so one app can only write its own log slice (a forged app id is rejected).
- The sink is **fail-safe** (a down/slow ingest never blocks or crashes the app — it keeps Console+File),
  **no-loop** (never forwards its own HTTP-transport logs), and **batched + bounded** (async `Channel`,
  drop-oldest when full).
- **Opt-out** via config `AppLog:ForwardToCentral` (default `true`). **Free mode** has no control plane, so
  only Console + File are wired.
- New public API: `Asdamir.Core.ErrorHandling.Logging.AppLogServiceToken` (**Core `1.6.0`**);
  `Asdamir.Data.Logging.AppLogForwardSink` + `AppLogForwardOptions` (**Data `1.4.0`**);
  `GatewayProgram.sbn` emits the 3-sink wiring (**Tools `1.4.6`**). `SerilogBootstrap.UseWithDatabase` is now
  `[Obsolete]` (direct-DB sink — use the forward sink in a generated app).

**Existing generated apps:** an app from an earlier CLI has no Serilog — add the 3-sink
`builder.Host.UseSerilog(…)` block to your Gateway `Program.cs` (or regenerate), and bump
`Asdamir.Core`/`Data` to `1.6.0`/`1.4.0`.

## [Tools 1.4.1] — 2026-07-22

### Added — (CLI, `Asdamir.Tools`) `asdamir audit permissions` (AUD016) — permission/policy-completeness gate

A static gate that cross-checks every `perm` value a Gateway authorization policy **requires**
(`RequireClaim("perm","X")` / `HasClaim("perm","X")`, incl. inside `RequireAssertion(ctx => …)`) against the
codes the tree's SQL seeds **supply** — the `Name`s in `dbo.Permissions` plus the role codes in
`dbo.Roles` / `dbo.UserAppRoles`. A policy requiring a `perm` that is neither a seeded permission nor a role
code can never be satisfied (the app-login JWT carries role codes + granted permission codes as `perm`
claims) → every request silently `403`s, and claim-injecting tests miss it. `--path` is repeatable (point one
at `src`, one at `db`); **any finding fails the build (exit 1)**. Sibling of the AUD015 localization gate;
suppress a policy line with `// audit-lint:ignore AUD016`.

## [1.5.0 — Core 1.5.0 · Data 1.3.1] — 2026-07-21

### Changed — BREAKING (`Asdamir.Core 1.5.0`): background-run handler takes a run context

`IBackgroundJobHandler.ExecuteAsync` now takes a single **`BackgroundRunContext`** instead of the loose
`(string? payload, IProgressReporter progress, CancellationToken ct)`:

```csharp
Task<string?> ExecuteAsync(BackgroundRunContext context);   // was (payload, progress, ct)
```

`BackgroundRunContext` (`Asdamir.Core.BackgroundRuns`, a `sealed record`) carries everything the runner
already knows about the run in ONE object — `RunId`, `TenantId`, `Payload`, `Progress`, `CancellationToken` —
so future additions extend the context without another signature break (no loose-params + context mix).

- **Why:** the old signature gave the handler **no RunId**, so a job body could not write a back-link from
  its own business record to the framework's `BackgroundRuns` row — two-way audit traceability was
  impossible. `context.RunId` is now the same value `EnqueueAsync` returned and `GetStatusAsync(runId).RunId`
  reports.
- **Migration:** replace `ExecuteAsync(payload, progress, ct)` with `ExecuteAsync(context)` and read
  `context.Payload` / `context.Progress` / `context.CancellationToken`; use `context.RunId` for the back-link.
  The API is fresh (published `1.4.0`), so there is **no `[Obsolete]` bridge** — a coordinated bump.
- **`Asdamir.Data 1.3.1`** (patch): the hosted runner builds the context and calls `ExecuteAsync(context)`;
  its own public surface is unchanged. Web / Payments / Tools unchanged (the `new app` template emits no
  handler body, so generated apps are unaffected).

## [1.4.0 — Core 1.4.0 · Data 1.3.0 · Web 1.3.1 · Tools 1.4.0] — 2026-07-20

### Added — Gateway background-run / progress primitive (Core 1.4.0 + Data 1.3.0)

The reusable way to run a heavy operation off the request thread: **trigger → run in the background → poll
status/progress**, so a long op (a large reconciliation, a bulk import) never blocks a request.
`IBackgroundRunService` (enqueue → RunId; get status = state + progress + result ref + error summary) with an
app-defined `IBackgroundJobHandler` (keyed by a `JobType` string — it can wrap an existing engine without
changing its signature). Durable per-run state (survives a restart — a ghost "Running" is recovered to
`Interrupted` at startup), throttled progress reporting (no per-row DB write), a default reject-duplicate
concurrency policy, and a single-node HA note. Self-hosted `BackgroundService` + channel (no external broker).
`AddBackgroundRuns()` + `AddBackgroundJob<T>()`. See [Background Runs](fundamentals/background-runs.md).

### Added — generator wiring for the background-run primitive (Tools 1.4.0)

`asdamir new app` (BOTH modes) now scaffolds the primitive by default: `AddBackgroundRuns` in the Gateway, a
fail-closed tenant-scoped `GET /background-runs/{id}` status endpoint (another tenant's run id → 404), and the
store migration into the app's own DB. No job handlers are registered — the runner idles until you add one.

### Added — localization-completeness gate (Tools 1.4.0)

- **`audit localization` (AUD015)** — a static gate that cross-checks every `L["…"]` used in `.razor`/`.cs`
  against every seeded key; a key that is unseeded or seeded in fewer than all three cultures is a build
  error (the raw key would otherwise render on screen). Dynamic `L[$"…{x}"]` keys are reported as INFO.
- **`localization verify`** — diffs the seed files' `(key, culture)` pairs against the live database to catch
  a key that is seeded but was never applied (apply-drift).

### Changed — `ApiStringLocalizer` missing-key warning deduped (Web 1.3.1)

The "localization key not found" warning now fires once per (cache-generation, culture, key) instead of on
every resolution, so a missing key surfaces in the logs without flooding them.

### Fixed — FeatureManager value-type fallback (Data 1.3.0, folds in the never-published Data 1.2.1)

The Data `1.2.1` patch (FeatureManager value-type fallback fix) ships inside Data `1.3.0` — it was never
published as a separate package.

## [Tools 1.3.15] — 2026-07-19

### Added — generated apps: profile menu + self-service password change (BOTH modes)

- **Profile menu (topbar):** every generated app's `MainLayout` now renders the avatar/name as a native
  `<details>/<summary>` dropdown (no JS, keyboard accessible, CSP-clean) with **Change Password**
  (→ `/change-password`) and **Sign out** (moved inside the menu — no standalone logout icon). New localized
  keys `App.Shell.UserMenu` / `App.Shell.ChangePassword` seeded in both models (tr/en/ru).
- **Self-service `/change-password` page in BOTH modes** (previously free-only and forced): a neutral
  current + new + confirm card rendered inside the app shell (`current-password`/`new-password`
  autocomplete). Both modes post to the SAME route, **`gateway/auth/change-password`** — the free Gateway
  serves it locally (unchanged endpoint), the commercial Gateway gains a **new proxy** to AppManagement's
  `app-change-password` (appCode injected exactly like the login proxy; failures surface the engine's ONE
  opaque localized ProblemDetails via `ToUserMessageAsync`). On success every refresh token is revoked
  server-side, so the page signs the user out and returns to login with a localized success note
  (`App.ChangePw.Done`).

### Removed — the forced first-login password-change flow (free mode)

- Product decision (Orhan): **no app forces a first-login password change; every app offers self-service
  instead.** The login redirect (`MustChangePassword`), the `AppLoginResponse` flag, the
  `User_GetForcePasswordChange` proc + repository read and the `ForcedHint` copy are gone; the free seed now
  creates the starter admin with `ForcePasswordChange = 0` (the column stays, defaulted off, and
  `User_ChangePassword` still resets it).
- **Trade-off, accepted:** the printed starter/bootstrap password now stays valid until the operator changes
  it — change it promptly via the profile menu (the docs say so explicitly).
- E2E updated: the free-app slice now walks login → **direct dashboard** → profile menu → self-service
  change → revoked sessions → re-login with the new password.

## [Web 1.3.0] — 2026-07-18

### Changed — `AsdamirJsonFilePicker` → `AsdamirFilePicker` (Web; general-purpose, real drag & drop)

The Asdamir.Web file-picker component is renamed and generalized into a **content-agnostic**
`AsdamirFilePicker`. The old component's JSON-specific logic (parse/validate/analyze/preview and its
models) had zero usage — dead code — and is removed; the component now only selects a file and hands the
`IBrowserFile` to the caller (`OnFileSelected` / `OnCleared` — the caller streams the content). Drag & drop
is now REAL: the raw `<InputFile>` stretches invisibly over the styled drop zone (via a `::deep`-scoped
overlay — a child component's rendered input carries no CSS-isolation scope attribute), so click-to-browse
AND a native drop land on the same input — no JS interop. Surface: `Accept` (also enforced component-side,
since a drop bypasses the browse-dialog filter), `MaxFileSize`, `Disabled`, `IsProcessing`, text parameters
with English defaults, a parent-side `Clear()`. Single-file only. This is a breaking rename for any external
consumer of the old component. Published as `Asdamir.Web 1.3.0`.

## [Tools 1.3.14]

### Fixed — reserved-word column names now produce valid SQL (identifier bracket-quoting)

`asdamir new entity` / `new feature` / `add field` now **[bracket]-quote every table and column identifier** in
the generated DDL, CRUD stored procedures, and sample-seed migration. Before this, a field whose name is a
T-SQL reserved word — `RowCount`, `Order`, `User`, `Group`, `Key`, `Percent`, … — emitted a bare
`RowCount INT NOT NULL` column definition, which fails at apply time with *"Incorrect syntax near the keyword
'RowCount'"* so the `CREATE TABLE` never runs. Bracketing is applied to **all** identifiers (not a reserved-word
allowlist, which can never be complete); parameters (`@Name`) are intentionally left unquoted — a reserved word
is valid as an `@`-prefixed parameter name. Verified end to end: a reserved-word entity migration now applies to
a real SQL Server and round-trips, pinned by a `Category=Scaffold` regression test.

### Changed — generated `run-tests.sh` excludes `Category=Integration`/`E2E` from the fast default run

The scaffolded `run-tests.sh` now runs `dotnet test --filter "Category!=Integration&Category!=E2E"`, so once a
developer adds Docker-only Integration or real-browser E2E tests to a generated app, the default fast run stays
Docker-free (run them explicitly with `--filter "Category=Integration"`). A fresh app has no such tests, so the
filter changes nothing for it.

## [Tools 1.3.12]

Generated apps (`asdamir new app`, free + commercial) gain two direct security/observability capabilities,
both proven end to end by the scaffold + browser E2E.

### Added — generated apps now enforce a nonce-based Content-Security-Policy

The Server previously shipped with CSP off. Generated apps now wire `UseCspNonce` + a strict
`Content-Security-Policy` (`script-src 'self' 'nonce-…'`); `App.razor` stamps the same per-request nonce
(URL-safe base64 so header + attribute match) on its single inline `<script>`. The change-password page's
inline toggle folds into that one nonced block (no per-page scripts), and the external Google-Fonts `@import`
is dropped (it violates the strict policy — self-host a woff2 to restore Inter).

### Added — generated apps now have an audit trail

A global `AuditActionFilter` records every state-changing request (POST/PUT/PATCH/DELETE) to the app's OWN
`dbo.AuditLog` — who did what, to which target, with what outcome. `AuditTrailController` serves it at
`GET gateway/admin/audittrail`; endpoints opt out with `[SkipAudit]` and refine the label with `[AuditAction]`.
The `dbo.AuditLog` table + `AuditLog_Insert`/`AuditLog_List` procs ship in the app's schema migration.

## [Tools 1.3.11]

### Fixed — generated apps: a session survived app teardown / restart (server-side session registry) (`Asdamir.Tools`)

A generated app's auth cookie was **self-contained**: the server held no session, so a cookie stayed valid
as long as it decrypted and hadn't expired. Two things combined into a real hole: **(1)** Data Protection
keys persist **outside** the app folder (`~/.aspnet/DataProtection-Keys/`, keyed by the stable
`DataProtection:ApplicationName`), so **deleting an app and re-creating it under the same name reused the same
key ring** and the old cookie still verified; **(2)** cookie auth had no server-side validation, so a restart
or a fresh (empty) DB didn't drop the session — the old cookie **landed on the dashboard without a login**.

The generated Server template now ships a server-side session registry:

- A new **`Auth/AppUserSessionStore.cs`** — an in-memory (singleton) registry of active sessions by `sub`.
- **Sign-in registers** the session (`Login.razor` → `Sessions.Register(sub)`); **sign-out removes** it
  (`AuthEndpoints` `/logout`).
- **`OnValidatePrincipal`** rejects any cookie whose `sub` is not in the store. Because the store is
  in-memory, a **process restart clears it → every cookie is rejected until the user signs in again**, and a
  torn-down + re-created app starts with an empty store.

Verified end-to-end on a free-mode app: same auth cookie returns **HTTP 200** on `/` before a restart and
**HTTP 302 → /login** after.

## [Tools 1.3.10]

### Added — restart reminder after `new entity`/`new page`/`new feature`/`add field` auto-applies a migration (`Asdamir.Tools`)

Now that these commands **apply the migration by default** (1.3.9), the one missing step was easy to forget:
a running generated app **caches its DB-backed menu + localization + config at startup** and **registers new
controllers at startup**, so a freshly-applied page/menu/field does **not** appear until the app is restarted.
That produced the confusing "I added a page but its menu didn't show" — the DB was correct; the app was still
serving its startup cache.

The scaffolders now print a restart reminder **after a migration is actually applied** (not on `--no-db`),
naming the app's own script:

```
✓ Feature 'Order' ready.
  ↻ Restart the app for the change to show (menu/localization is cached at startup):  ./restart-myapp.sh
```

- One reminder per command — `new feature` suppresses the entity/page steps' reminders and prints a single one.
- Locates the app's `restart-<app>.sh` by glob (every generated app ships one); falls back to a generic line.
- Commercial `new page` (whose AsdamirVault seeds are applied separately) prints a matching "then restart"
  note next to its "apply to AsdamirVault" guidance.

## [Tools 1.3.9]

### Changed — `new entity` / `new page` / `new feature` / `add field` run from the app root + auto-apply the migration (`Asdamir.Tools`)

These four commands no longer need you to `cd src/<App>.Gateway` first — run them **from the app root** and
each finds the right project itself (the nearest `.sln`, then `src/<App>.Gateway` / `src/<App>.Server`).
Running from inside the Gateway/Server directory still works (backward-compatible); `--output` /
`--gateway-dir` / `--server-dir` override the auto-detection. If you're not inside an Asdamir app they now
fail fast with *"Not inside an Asdamir app (no .sln found…)"* instead of scaffolding into the wrong place.

They also **apply the generated migration by default** — through the same journaled `db apply` runner,
resolving the connection from the Gateway user-secret `ConnectionStrings:Default` (the passwordless
resolution `db apply` already uses; explicit `--connection`/`-S`/`-d`/`-U`/`-P` override it). So
`asdamir new feature Order …` from the app root scaffolds **and** creates the table in one step — no `cd`,
no separate `db apply`.

- **`--no-db`** (new, on all four) scaffolds files only — don't touch SQL (offline / CI / review-first).
  It prints the exact `asdamir db apply --migrations <path>` line to run later.
- If **no connection is resolvable** (no secret, no flags), the migration is still **generated** and the
  command prints the `db apply` recovery line — never left blind, never a hard failure.
- `--apply` (the old opt-in flag on `new entity` / `new feature`) is now a **deprecated no-op** — apply is
  the default; use `--no-db` to opt out.
- `db apply` is unchanged and stays — it's what you run over the app's lifetime (clone, CI, prod);
  `new entity`/`new feature` just run it once for you at generation. Idempotent (the journaled runner skips
  already-applied migrations).

## [Tools 1.3.8]

### Fixed — `rollback app`: hide the AsdamirVault line when the mode can't be determined (`Asdamir.Tools`)

When the app **directory was already gone**, `rollback app` couldn't tell free from commercial (the free signal
lives in `db/migrations`), so it fell back to printing the commercial vault lines — a scary, irrelevant
"App registration (AsdamirVault): NOT purged …" for what may well have been a free app that never had a
registration (and nothing could act anyway without a connection). The vault line is now shown **only** when the
app is **known-commercial** (its directory is present and not free-mode) **or** `--vault-connection` was passed
explicitly (honoured in any mode). Undetermined mode + no `--vault-connection` → **silent** (the `App DB` line
stays — it's still actionable with `--connection`). Behaviour unchanged; visibility only.

## [Tools 1.3.7]

### Fixed — `rollback app` resolves the DB connection from the Gateway user-secret (no orphan DBs) (`Asdamir.Tools`)

`rollback app <Name>` said "App DB: SKIP — no connection (database not dropped)" even though `new app` had
prompted for the SQL password and stored it in the Gateway user-secret (`ConnectionStrings:Default`) — the same
value `db apply` reads. So `rollback app` deleted the directory but left the database behind (an orphan). It now
resolves the connection in the **same order as `db apply`** (reusing its resolver, no duplication): explicit
`--connection` → `-S/-d/-U/-P` flags → the **Gateway user-secret**. So `rollback app <Name>` with **no flags**
drops the DB. The secret is read **before** the directory is deleted (it holds the UserSecretsId); the
confirmation shows the resolved server + database and its source (**never** the password), and DROP DATABASE
stays idempotent (`IF DB_ID IS NULL`). Works in free + commercial mode.

## [Tools 1.3.6]

### Fixed — `rollback app`: clearer AsdamirVault wording + hidden in free mode (`Asdamir.Tools`)

`rollback app`'s teardown lines read `AsdamirVault: NOT purged …`, which sounded like the **AsdamirVault
database** could be purged (it can't) and frightened users. Two fixes: (1) the wording is now **"App
registration (AsdamirVault)"** and spells out that it removes the app's **registration + AppId-scoped rows** via
`App_Purge`, **NOT** the AsdamirVault DB (which is never dropped); (2) a **free-mode** app has no control-plane
registration, so the line is **hidden entirely** (no more "N/A — free-mode app" noise). Behaviour is unchanged —
only the messaging and the free-mode visibility. When the mode can't be determined (the app directory is already
gone), the line still shows, with the clear wording.

## [Tools 1.3.5]

### Changed — generated `restart-<app>.sh` frees the PORT, not just the process by name (`Asdamir.Tools`)

The generated restart script killed the old tiers by process name (`pkill -f "<App>.Gateway"/"<App>.Server"`),
which misses the real failure: a **different** app squatting the port (e.g. DemoPay's Server on `7010`) — name-kill
never finds it, so the new app can't bind. Restart stopping is now **two-layered**: the name-targeted kill (kept)
**plus** a **port-targeted** one that frees the Gateway/Server port whoever holds it (`lsof -ti:<port>`, `fuser`
fallback). It **warns before killing another process** ("Port 7010 is held by PID … — stopping it."), then
**verifies the port actually freed** (3×1s, escalating to SIGKILL) and **fails fast** (`exit 1`) rather than a
blind start into a bound port. Ports are parsed from the script's `GATEWAY_URL`/`SERVER_URL` (not hardcoded).

## [Tools 1.3.4]

### Changed — `asdamir new app` creates the database + applies migrations too (generate → run) (`Asdamir.Tools`)

Building on the auto-secret configuration, `new app` now also **sets up the database** — it runs
`db apply --create-database` for you (reusing the SAME journaled runner, no duplication; `CREATE DATABASE` is
idempotent via `IF DB_ID IS NULL`, and applied migrations are skipped). So a free app is **generate → run**:
`asdamir new app` → `./restart-<app>.sh`. It runs only when a real password was supplied (a masked prompt or a
full `--connection-string`); an **empty password** or the new **`--no-db`** flag scaffolds files only and prints
the `db apply` line for later (offline / CI / review-first). If the DB setup fails (server unreachable, no
rights) the files are still generated and the exact `cd <app> && asdamir db apply …` recovery command is printed
— never left half-done. `db apply` itself is unchanged and still used over the app's lifetime.

## [Tools 1.3.3]

### Changed — `asdamir new app` is run-ready: it auto-configures the Gateway dev user-secrets (`Asdamir.Tools`)

`new app` already asks for the SQL user + a masked password; it now **writes the Gateway's dev user-secrets**
itself so the app runs with no hand-editing — cutting the old 6-step "next steps" checklist to **2 commands**
(`asdamir db apply` → `./restart-<app>.sh`). It sets: a **CSPRNG `Jwt:Key`** (free mode only — the Gateway owns
its JWT; commercial mode's `Jwt:Key` must equal AppManagement's, so it stays manual), a **CSPRNG
`Security:EncryptionKey`**, and **`ConnectionStrings:Default`** (only when a real password was supplied — masked
prompt or a full `--connection-string`; an empty password keeps the printed manual line). Secrets go to
**user-secrets, NEVER `appsettings.json`** (the security model is unchanged), and the masked password is never
echoed back. New **`--no-secrets`** flag opts out (CI / external secret store) and restores the full manual
block. `--yes`/CI is unaffected (the CSPRNG keys are still generated; the connection string comes from
`--connection-string` if given).

## [Tools 1.3.2]

### Added — `asdamir rollback app <Name>`: whole-app teardown, the symmetric inverse of `new app` (`Asdamir.Tools`)

`rollback` gained an `app` subcommand that tears down a generated app end-to-end — the inverse of `new app`
(previously there was no CLI path back; you had to `DROP DATABASE` + `rm -rf` by hand). It removes: the generated
**directory** (the dir whose `<Name>.sln` exists — the guard against deleting the wrong dir), the app's **OWN
database** (`DROP DATABASE`, free **and** commercial), and — in commercial mode with `--vault-connection` — the
**AsdamirVault registration** + all AppId-scoped rows via the existing `dbo.App_Purge` proc. DESTRUCTIVE +
interactive by default (shows the full path + server/database + vault code, asks `[y/N]`; `-y`/`--yes` for
scripts). Fail-closed: it NEVER drops a protected DB (`AsdamirVault`/`master`/`model`/`msdb`/`tempdb`) and
`App_Purge` refuses the self-app. Every step is conditional + idempotent (a missing dir/DB/registration is
"already gone", never an error). Implemented as a subcommand, so the bare `rollback <Feature>` form is unaffected.

## [Tools 1.3.1]

### Fixed — `asdamir new app` prompts for SQL auth (user/password), not a Windows-only Trusted_Connection (`Asdamir.Tools`)

The interactive `new app` flow defaulted the connection string to `Trusted_Connection=True` (Windows integrated
auth), which is not portable to Linux/macOS/containers. It now asks for the **SQL user** (default `sa`) and a
**masked SQL password**, and composes a cross-platform **SQL-auth** connection string
(`Server=<host>,1433;Database=<db>;User Id=<user>;Password=…;TrustServerCertificate=True;`). A real password is
never written to `appsettings.json` (left empty, secret-free) — it goes to `dotnet user-secrets` per the printed
next steps (which use the entered user + a `<your-password>` placeholder, so the masked password is never echoed
back). The generated Gateway smoke-test factory's placeholder connection string was made portable too.

## [Data 1.2.1]

### Fixed — `FeatureManager.GetConfigurationAsync<T>` global fallback for value types (`Asdamir.Data`)

- **`GetConfigurationAsync<int>` / `<bool>` / any value type now correctly falls back to the global key.** It
  decided the tenant-scoped key's presence with `Get<T>() is not null`, but a value type binds to `default(T)`
  (0 / false) when the key is ABSENT — so the guard passed and the global fallback was unreachable, returning
  `default(T)` instead of the global value. Now uses `IConfigurationSection.Exists()`. Reference types were
  unaffected. Patch over the published `1.2.0`.

## [Core 1.3.0]

### Added — `Jwt:ConsoleAudience` for a cryptographic control-plane token boundary (`Asdamir.Core`)

- **`JwtService` now supports an optional distinct audience for control-plane tokens.** When
  `Jwt:ConsoleAudience` is configured, a token minted with `token_use=console` is stamped with THAT audience
  instead of `Jwt:Audience`; every other token keeps `Jwt:Audience` unchanged. This lets a host run two
  audience-scoped JWT bearer schemes so a lower-privilege token is rejected at the **authentication layer** on
  control-plane endpoints — not merely by a claim filter. **Additive and backward-compatible**: unset →
  console tokens fall back to `Jwt:Audience` (prior behavior). **Only `Asdamir.Core` is bumped;
  `Asdamir.Data`/`Web`/`Payments` remain `1.2.0` (no code change).**

## [Tools 1.3.0]

### Added — opt-in end-user billing scaffold (`asdamir new app --billing`)

- **`asdamir new app --billing`** (off by default) scaffolds an **end-user payment page** into a generated
  app (commercial mode only). It emits, all fully conditional on the flag:
  - a **Payment page** (`Payment.razor` at `/billing`) — lists plans, shows the current subscription, starts
    checkout with a **redirect to the tenant's Paddle hosted page** (pass-through Merchant-of-Record). When
    Paddle isn't configured yet it shows a calm localized message (never a raw status code / crash). Scoped
    CSS, no inline style, no inline script (CSP-safe).
  - a **Gateway proxy** (`gateway/billing/*` → AppManagement `api/admin/billing/*`) — forwards the bearer
    (whose `app_code` claim AppManagement uses to resolve the app's `AppId`); holds no DB, no Paddle secret.
  - an **AsdamirVault seed** (`db/admin-onboarding/seed_billing.sql`) — the `billing.view` permission + Admin
    grant + `/billing` nav menu row + `Billing.Page.*` / `Menu.Billing` localization (tr-TR/en-US/ru-RU) +
    `Payment:Paddle:*` / `Payment:Crypto:*` config templates (secrets seeded empty + encrypted, per-tenant).
- **Backward-compatible:** WITHOUT `--billing` a generated app is byte-identical to before — not one billing
  file is emitted.
- **`--billing --mode free` (Model B) is supported** — a free app gets **self-contained** billing: the
  Gateway serves billing LOCALLY from the app's own DB via the new open-core **`Asdamir.Payments`** package
  (`LocalDbBillingStore` + Paddle/crypto rails + local webhook) — no control plane, no central secret. It
  emits a local Gateway billing + webhook controller, the shared Payment page, and the app-own-DB billing
  schema/procs/seed migrations. Model A (commercial) output is unchanged.

## [Asdamir.Payments 1.2.0]

### Added — new package: the payment rails

- **`Asdamir.Payments`** (nuget) — the concrete payment plumbing on top of `Asdamir.Core`'s `IPaymentProvider`
  contract: `PaddlePaymentProvider` (Merchant-of-Record, pass-through — each tenant/app connects its own
  account) + a default-off crypto provider, a `PaymentService` facade, a store-agnostic `BillingWebhookProcessor`,
  the operational `IBillingStore`, the shared billing DTOs, an `AddPayments(...)` DI extension, and
  **`LocalDbBillingStore`** (app-local, single-tenant, over Core's `IDbConnectionFactory`). Free-mode apps
  consume it for self-contained (Model B) billing. Cohort-aligned at `1.2.0`.

- **FluentUI v5 migration** (`feature/fluentui-v5`) — pinned to the v5 RC (`5.0.0-rc.4-26180.1`); awaiting
  GA before merge to `main`. Not yet released.
- **No CI/CD** — `.github/workflows/*` were removed (GitHub Actions billing). The process is plain
  `git pull` / `git push` to `main`; verify locally before every push (`dotnet build` 0 warnings ·
  `./run-tests.sh` · `audit lint`).

## [Tools 1.2.2] — 2026-07-08

### Added
- **`audit lint` gains `AUD013` — the inline-style gate.** A raw inline `style="…"` attribute in a
  `.razor`/`.sbn` file now fails the audit (use scoped `.razor.css` classes instead — the framework's CSS
  isolation convention). `audit lint` now scans `.razor` + `.sbn` as well as `.cs`; each rule declares its
  file types. **Exempt:** the CSS-variable pattern `style="--x:@value"` (the supported way to pass a
  per-item dynamic value into scoped CSS) and a FluentUI `Style="…"` component parameter (capital `S`).

### Changed
- Framework auth components (`AccessDenied`, `ForgotPasswordDialog`, `ResetPasswordComponent`,
  `SessionWarningDialog`) moved their inline styles to scoped `.razor.css` — no visual change. The unused
  `Style` passthrough parameter on `AsdamirContentCard` was removed (use `AdditionalClass` + scoped CSS).

## [1.2.0] — 2026-07-08  ·  Core / Data / Web

### Added
- **`IPaymentProvider` + `PaymentProviderOptions` (`Asdamir.Core`)** — a new open-core abstraction for
  payment rails: `CreateCustomer` / `CreateCheckoutSession` / `CreateSubscription` / `CancelSubscription`
  / `VerifyWebhook` / `Refund`, all returning `Result<T>` (no exceptions on expected failure), with
  bind-time options. No SDK dependency — implement it to plug in your own rail. (This additive public API
  is the minor-version driver, `1.1.2` → `1.2.0`.)

### Changed
- **Public XML-doc gate is ON for all of open core (`Asdamir.Core` + `Asdamir.Data` + `Asdamir.Web`).**
  Every public member now carries an XML-doc comment; `GenerateDocumentationFile=true` with CS1591 no
  longer suppressed, so a new undocumented public member fails the build. Full IntelliSense coverage for
  consumers. Docs-only — no behaviour change.

## [1.1.2] — 2026-07-04  ·  Core / Data / Web

- **`Asdamir.Core`** — token-audience support: `IJwtService.IssueTokens` gains optional `tokenUse` /
  `appCode` parameters that emit `token_use` (control-plane vs app) and `app_code` claims, so a
  control-plane endpoint can reject an app-login token at the authorization layer.
- **`Asdamir.Web`** — removed unused code: the uncalled `IRateLimitService.GetLimitInfoAsync` /
  `RateLimitInfo`, and the dead `DatabaseDynamicResourceStore` (the active DB-backed localizer is
  `LocalizationHttpClient`). No behaviour change.
- **`Asdamir.Data`** — no change; republished at 1.1.2 to keep the Core/Data/Web trio version-aligned.
- Still FluentUI **v4**-based — the v5 migration stays on its branch until GA.

## [Tools 1.2.1] — 2026-07-07

- **`Asdamir.Tools` 1.2.1 — free-mode auth hardening + first-login password change** (PATCH;
  backward-compatible — only the generated **free-mode** output changes, a `commercial` app is unchanged).
  - **Constant-time login (no user-enumeration):** a free app's login pays the same password-hash verify
    cost on an unknown email as on a known one, so response timing no longer reveals whether an account
    exists.
  - **Seeded config now actually applies:** a free app synchronously loads its own `AppConfigurations` at
    startup, so seeded `RateLimiting:*` / `Security:*` / OTP settings reach the rate-limiter and options
    instead of silently falling back to code defaults.
  - **Fail-closed at-rest key:** a free app now throws at startup if `Security:EncryptionKey` is missing
    (like `Jwt:Key`) — no demo-key fallback; the quick-start banner adds the key step.
  - **First-login forced password change:** a free app ships a `ForcePasswordChange` flag on the starter
    admin; login reports it, the UI redirects to a new change-password page, and the endpoint verifies the
    current password, sets the new one, clears the flag, and revokes existing sessions.
  - **Cleaner quick-start:** `new app` no longer prints a plaintext database password — it uses the
    passwordless `db apply` (which resolves the connection from the Gateway user-secret).

## [Tools 1.2.0] — 2026-07-06

- **`Asdamir.Tools` 1.2.0 — a new self-contained FREE app mode** (MINOR; backward-compatible, the default
  is still `commercial`). `asdamir new app <Name> --mode free|commercial` (default `commercial`) picks where
  a generated app's identity/RBAC/menu/localization/config live:
  - **free** = the app is self-contained with **no control plane**. The management tables + `AppId`-free,
    single-tenant stored procs are emitted into the app's **own** database (schema + procs + a seed for the
    starter admin, Admin role, permissions, Dashboard menu, config and localization), and the Gateway
    **issues + validates its own JWTs** (Asdamir.Core `JwtService`) and serves auth/menu/localization/
    client-settings locally. Login gate is "user exists + active"; logging is file + console.
  - **commercial** (default) = unchanged: identity/menus/permissions/localization/config live centrally in
    `AsdamirVault`, managed from AppManagement; the Gateway proxies to it.
- **`db apply` passwordless connection fallback** — when no connection flags are given, it resolves
  `ConnectionStrings:Default` from the Gateway user-secret (via the `*.Gateway` project's `UserSecretsId`),
  then the `ConnectionStrings__Default` env var. So `asdamir db apply --create-database` works with no SQL
  password on the command line. Explicit flags still take precedence.
- **`new feature` / `new page`** in a free app emit the menu/permission + localization seeds as
  `V*__freemode_{menu,localize}_<plural>.sql` migrations into the app's own `db/migrations` (no
  `--vault-connection`). **`rollback`** in a free app tears those down symmetrically over the app
  connection (menu/permission/grants + localization + seed-journal + the seed migration files).
- **Scaffolding polish:** the onboarding banner is mode-branched (free wording; zero `AsdamirVault`/
  `AppManagement` references), `register_<app>.sql` is emitted for commercial only, generated apps pin
  `Asdamir.Core/Data/Web = 1.1.2` (published — was a `0.1.0-preview.*` float that broke restore), and the
  sample-seed rows are English (`Sample <Field> N`). Core/Data/Web unchanged at 1.1.2.

## [Tools 1.1.4] — 2026-07-04

- **`Asdamir.Tools` 1.1.4** — generated-template fixes: pin **`Microsoft.OpenApi 2.7.5`** in the generated
  `Directory.Packages` (closes NU1903/GHSA-v5pm so a scaffolded app builds under `TreatWarningsAsErrors`),
  templater **fail-fast** on an unknown member / unsupported parenthesis (was silently emitting empty/wrong
  fragments), and the **stale-TRX + skip-as-fail** fix in the generated `run-tests.sh`. Core/Data/Web
  unchanged at 1.1.1.

## [Tools 1.1.3] — 2026-06-30

- **`Asdamir.Tools` 1.1.3** — core workflow automation: `asdamir new feature <Name>` (entity + page +
  menu/permission/localization seeds in one command) and `asdamir rollback <Name>` (undo a generated
  feature across code + app-DB table + AsdamirVault menu/permissions). Two-DB apply is opt-in
  (`--apply` for the app DB, `--vault-connection` for AsdamirVault).

## [Tools 1.1.2] — 2026-06-28

- **`Asdamir.Tools` 1.1.2** — every generated app now ships an executable `run-tests.sh` (clean
  PASS/FAIL per test via TRX parse, same as the framework's).

## [1.1.1] — 2026-06-27  ·  Core / Data / Web

- **`Asdamir.Web`** — rate-limiter fix (fixed-window counter correctness).
- **`Asdamir.Tools`** generator changes rolled into the open-core release.

## [Tools 1.1.0] — 2026-06-26

- **`Asdamir.Tools` 1.1.0** — richer generated test suite: `asdamir new entity` now emits an update
  round-trip test, a list test (both service-level against an in-memory fake repo) and an **API
  auth-guard test** (`WebApplicationFactory`, token-less `GET` → 401), in addition to the existing
  create/get/delete/validator tests — **6 tests per entity, all DB-free**. `ScaffoldSmokeTests` now runs
  `dotnet test` on the generated solution, so a broken generated test fails the build. (Core/Data/Web
  unchanged at 1.0.4 at the time.)

## [1.0.4] — 2026-06-23  ·  Core / Data / Web / Tools

- Auto-DI by convention in generated Gateways (reflection scan registers `I<Name>Repository`/
  `I<Name>Service` — no per-entity `AddScoped`), DB-backed UI localization end-to-end, the topbar
  (theme / dark-mode / language) in generated Server hosts, and nav-menu label localization via
  `Menu.<Slug>` keys. Scaffold smoke test cut from ~16 min to ~10 s.
- Rolls up the intermediate `1.0.1`–`1.0.3` open-core bumps:
  - **1.0.1** (2026-06-22) — `Asdamir.Web.Http.ToUserMessageAsync` (the shared user-facing-error helper)
    + Core error-key fallback chain.
  - **1.0.2 / 1.0.3** (2026-06-23) — `Asdamir.Tools` scaffold template/command fixes, generated-app
    UI-auth + topbar wiring.

## [1.0.0] — 2026-06-20  ·  initial nuget.org publish

First public open-core release: `Asdamir.Core`, `Asdamir.Data`, `Asdamir.Web`, `Asdamir.Tools`
(LGPL-3.0). The CLI command was renamed `framework` → `asdamir` to match the brand/package/docs.

### Security

- **`CryptographyService`** — password hashing on **PBKDF2-SHA256, 210 000 iterations**, with a **16-byte
  per-record random salt**. Format: `$pbkdf2-sha256$210000$<salt>$<hash>`. `NeedsRehash` flags old-format
  hashes so callers can lazy-upgrade on login.
- **`EncryptionService`** — every encrypt uses a fresh 16-byte random IV (prepended to the ciphertext).
  A deterministic IV would leak plaintext equality.
- **`JwtService`** — enforces a minimum 64-byte signing key, reads access/refresh lifetimes from config,
  generates refresh tokens via `RandomNumberGenerator.GetBytes(32)`. The caller hashes (SHA-256) before
  DB insert.
- **`RouteAuthorizationMiddleware`** — exception path is **fail-closed** (`_isAuthorized = false` +
  redirect to `/access-denied` + Error log), never falling through to `true` on a catch.
- **`AppAuthStateProvider`** — does not carry the raw JWT in a claim; token access goes through
  `ITokenStore`.
- **`BearerHandler`** — 401 retry: on 401, call `IAuthorizationTokenService.TryRefreshTokenAsync` and
  replay the request once on success.
- **`AuthorizationRateLimiter`** — `IMemoryCache` + `SizeLimit` + thread-safety (bounded, no unbounded
  dictionary growth).
- **`AuthorizationCache`** — key includes `tenantId`, strips query strings, uses `IMemoryCache` +
  `SizeLimit`.
- **`AuthenticationBarrier`** — `TaskCompletionSource<bool>(RunContinuationsAsynchronously)` replaces a
  `SemaphoreSlim(0,1)` race.

### Reliability

- **`Web.Localization` (`SimpleStringLocalizer` + `LocalizationHttpClient`)** — cache-pin fix (`Lazy<T>`
  + force-refresh on lookup miss) and a background cache refresher.
- **`GlobalExceptionMiddleware`** — exception classification by type hierarchy (`DbException`, custom
  `EmailDeliveryException`) instead of locale-dependent `Message.Contains("database")`.
- **`HeaderTenantResolver`** — **advisory only**; tenant authority is the `tid` claim. The header survives
  for dev/test tooling.
- **`BaseValidator`** — `ApplyContextualRules` no longer appends rules on every call.
- **`WhiteListService`** — async-only API; sync-over-async overloads removed.
- **`RestErrorTranslator`** — uses `IHttpClientFactory`, not `new HttpClient()`.
- **`ModuleLoader`** — takes `IServiceCollection` parametrically; silent failures now log + throw.

### Added

- **`Asdamir.Web`** — shared FluentUI components (single version across the board).
- **`Asdamir.Data.HangfireJobs`** — `[DisableConcurrentExecution]`-wrapped base job + DI helpers.
- **`Asdamir.Data.Outbox`** — dispatcher background service + email/sms abstractions.
- **`Asdamir.Core.Modules`** — pluggable module loader for managed apps.

## AppManagement (control plane)

Asdamir also ships a commercial control plane — **AppManagement** — a Blazor admin console + REST API that
registers, configures and operates the apps built on the framework: central identity, roles, permissions,
menus, localization, configuration and logs, held once (scoped per app) and administered from one console.
It is not part of the open-core packages and is versioned and released separately.

## Naming

Package prefix is **`Asdamir.*`** throughout (NuGet ID, namespace) — `Asdamir.Core`, `Asdamir.Data`,
`Asdamir.Web`, `Asdamir.Tools`. The GitHub repo folder is kept as `entframework` on purpose; the
product/brand is **Asdamir**. No source, comment, or test references any brand name from a legacy upstream
integration, and the legacy `Ent*` / `Framework.*` names are fully retired.
