# Localization

**Package:** `Asdamir.Web` · **Namespace:** `Asdamir.Web.Localization`

## Introduction

Asdamir localizes UI strings through an **API-backed** store rather than static `.resx` files, so translations are edited centrally (by operators, in the AdminConsole) and refreshed at runtime. It ships multi-culture support out of the box (**TR / EN / RU**) and caches resolved strings for performance.

## How it works

- An `IStringLocalizer`-compatible localizer (`ApiStringLocalizer`) resolves keys against a central localization API.
- Results are cached (`LocalizationCacheRefresher`) and refreshed when the source version changes.
- Authority lives in the AdminConsole's database; managed apps read from it and cache locally.
- The localization API client validates the server's TLS certificate. Validation is skipped **only in Development** — when `ASPNETCORE_ENVIRONMENT` is exactly `Development` *and* the host's `IHostEnvironment` (when one is registered) also reports Development — so a developer's self-signed certificate works, and a **warning is logged** whenever it is skipped. That warning must never appear outside a developer machine.

## Usage in components

```razor
@inject IStringLocalizer<MyComponent> L

<FluentLabel>@L["Users.Title"]</FluentLabel>
```

Missing keys fall back gracefully (requested culture → default culture → the key itself) so the UI never shows blanks.

## Editing translations

Operators manage keys and per-culture values in the AdminConsole **Localization editor**; changes propagate to managed apps via the orchestration sync push. There is no inline upsert/delete from consumer code — the central store is the single source of truth.

## Menu labels

Nav menu items are composed centrally (`dbo.Menus`, per app/`AppId`) and **localized**, not rendered from the raw stored `Name`. The generated `NavMenu` derives a stable key from each item's Url — `/order-items` → `Menu.OrderItems` — and resolves `L["Menu.<Slug>"]`, falling back to the raw `Name` only when no key is seeded. `asdamir new page` seeds the matching `Menu.<Slug>` key (all cultures) in its `localize_<entity>.sql`, so the menu label, page title and field labels all translate together when the culture changes.

## Scope: which application a string belongs to

Every row in `LocalizationResource` carries an **`AppId`**, and it decides who can read the string.

| `AppId` | Meaning | Who reads it |
|---|---|---|
| a managed app's id | that application's own strings | that app, through its Gateway |
| **the self-app id** | the **AdminConsole's own** strings | the console only |
| **`NULL`** | **global** — inherited by every managed app | every managed app; **not** the console |

The console reads with `AppId = SelfApp` and therefore does **not** inherit global rows: its own strings are
always stored against the self-app explicitly. That asymmetry is deliberate — it is what stops a row left
global by one application from silently becoming part of the operator console's vocabulary.

**`NULL` holds exactly two things, both the framework's own and identical in every application: the text of
its UI components, and (since `AsdamirVault_258`) the twelve error texts its exception handling can name
(`error.error.generic`, `error.database.error`, … — a managed app's Gateway words an unhandled error from them),
plus the two more a refusal a controller returns can be given (`error.validation.failed`,
`error.error.conflict`; `AsdamirVault_264`).** `AsdamirVault_137` moved
every stranded row onto the self-app; `AsdamirVault_160` then seeded, on purpose, the ~156 keys that the
package's components ask for (`BarcodeScanner.*`, `Ocr.*`, `IntPhone.*`, `Country.*`; the data grid's `Grid.*`
since `AsdamirVault_207`). They belong to the
framework, are identical for every application, and so every managed app inherits them through
`Localization_GetMapForApp` with no per-app rows — including apps registered long before. An app that wants
its own wording upserts the same key under its own `AppId`; its row wins.

Nothing else is global (the list is those two). A key that lands there **by accident** is invisible to the console and visible to
every app at once, which is exactly the defect 137 repaired. **If you seed a global row, mean it.**

### Text of the framework's own components

Components shipped in `Asdamir.Web` do not use `L["…"]`; they ask the host for text by key through
`IComponentLocalizer` and fall back to built-in English when the host has none or returns the key. A generated
app (Tools 2.1.5+) registers the bridge to its DB-backed localization:

```csharp
builder.Services.AddSingleton<ApiStringLocalizer>();
builder.Services.AddSingleton<IComponentLocalizer, ApiComponentLocalizer>();   // Asdamir.Web 2.8.0+
```

| App | Where the component text comes from |
|---|---|
| Managed (commercial) | the control plane's global rows (`AsdamirVault_160`) — nothing to seed per app |
| Free mode | the app's own seed (`FreeModeManagementSeed`, emitted by `asdamir new app --mode free`) |
| An app generated before Tools 2.1.5 | add the registration line above; a free-mode app also needs the component rows in its own `LocalizationResource` |

Without the registration the components still work — in English, in every culture.

The keys so far: `Grid.*` (`AsdamirVault_207`), `Confirm.*`, `Component.Close` / `Component.Dismiss` and
`FilePicker.*` (`AsdamirVault_208`), and the scanner, OCR and phone-input keys (`AsdamirVault_160`).

`(AppId, Key, Culture)` is **unique**. That mirrors the canonical writer's own MERGE key, so the same key can
never exist twice for one scope — the state in which an edit updates one copy while a reader serves another,
and a stale translation reads as a correct one.

### History, because the shape repeats

`AsdamirVault_033` mapped the self-app id to `NULL` on write, when `NULL` *was* the console's scope.
`AsdamirVault_080` moved the console's rows onto the self-app id and `_082` taught the readers to filter on it
— but the **writer was never updated**, so for 362 keys across eleven feature areas the console wrote to one
place and read from another. Its screens rendered raw keys on every fresh install while every managed app
inherited those same strings. `AsdamirVault_137` completes 080; the scoping is covered by
`LocalizationScopeIntegrationTests` and by an E2E guard that fails any page showing a raw key.

## Cultures

The framework's error-translation fallbacks cover `tr`, `en` and `ru`; add cultures by seeding their rows in the localization store.

## The time zone of what is shown

Times are stored in UTC and shown in one zone per application, set with `Display:TimeZoneId` (an IANA id such as
`Europe/Berlin`; it works on Windows and Linux alike, and so does a Windows id) in the UI host's `appsettings.json`. A
generated app's file is written with `Europe/Istanbul`; **without the setting the zone is UTC**:

```csharp
// Program.cs, after builder.Build()
DisplayTime.Configure(app.Configuration[DisplayTime.ConfigurationKey], app.Logger);
```

```razor
@using Asdamir.Web.Localization
<td>@row.CreatedUtc.ToDisplayTime().ToString("dd.MM.yyyy HH:mm")</td>
```

Do not use `ToLocalTime()` in a page: it is the zone of the machine the server runs on, and a container runs in UTC.
An id the machine does not know is a warning in the log at start, and the zone is UTC. The zone is the application's, not
each user's.

- **Say which zone it is.** `<AsdamirTimeZoneNote />` writes `Times: Europe/Berlin (UTC+01:00)` (key `TimeZone.Note`);
  `<AsdamirPageBar ShowTimeZone="true" …>` puts it in the page's header.
- **A grid column over a time** sets `IsInstant = true`: the cell, the search, the copy and the exported file hold the time
  in the zone, and the file's header names it.
- **A date filter** sends the day's own limits: `DisplayTime.StartOfDayUtc(from)` and, exclusive,
  `DisplayTime.StartOfDayUtc(to.AddDays(1))` — right also on the day the clock changes.
- **A business date** (an invoice date, a birthday) has no zone and is not converted.
- **A file your API writes** is the API's to label: it does not know the UI host's setting.

## See also

- [Error Handling](error-handling.md) — localized error messages share the same translation pipeline
- [UI Components](../ui-components.md)
