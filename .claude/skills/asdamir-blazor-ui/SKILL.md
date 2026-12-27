---
name: asdamir-blazor-ui
description: Use when adding or editing a Blazor component/page in Asdamir.Web, the AdminConsole, or a generated Server. Encodes the strict UI rules — CSS isolation (no inline styles), the FluentUI combobox/select z-index trap, FluentUI registration, and notifications/confirms. Trigger on "add a component/page", "style this", "the dropdown is behind", "show a confirm/toast", any .razor/.razor.css work.
---

# Asdamir Blazor UI conventions

Deep reference: `CLAUDE.md` → "Blazor styling" + "Combobox dropdown layering", `docs/ui-components.md`,
memory `2026-06-14-notification-service-real`.

> **Scaffolding a page is more than `.razor`.** `asdamir new page` (and `asdamir new feature`) emit not
> just `<Plural>List.razor` + `<Name>EditorDialog.razor` but also `db/admin-onboarding/seed_menu_<plural>.sql`
> (a role-based menu + the `<plural>.view` / `<plural>.manage` permissions) and `localize_<plural>.sql` — apply both to
> **AsdamirVault**. So a generated page already ships its nav-menu entry + permission; you don't register
> the menu by hand. See `asdamir-new-feature`.

## Theme + components come FROM the framework — apps consume, never copy (rule)
The whole visual identity is the **Asdamir theme** (palettes of our own), and it lives in **ONE place**: the
`Asdamir.Web` package ships it as a static web asset **`_content/Asdamir.Web/asdamir-theme.css`** (the
palette/tokens `:root`/`--asd-*`, the full `.asd-*` design system — buttons/tables/panels/pills/toolbars —,
self-hosted Inter fonts under `_content/Asdamir.Web/fonts/`, global FluentUI element theming, the
`html[data-skin]` skins, the disabled-button + `.asd-vscroll-*` scrollbar primitives).
- **Every app LINKS it and does NOT copy it.** `App.razor` links `@Assets["_content/Asdamir.Web/asdamir-theme.css"]`
  **before** the app's own `app.css`. `asdamir new app` emits exactly this (`ServerAppRazor.sbn`), and the
  generated `app.css` (`ServerAppCss.sbn`) is a **thin OVERRIDES-only stub** — NOT a copy of the design
  system. AppManagement links it too.
- **Consuming apps get it from NuGet.** A generated app references `Asdamir.Web` by `PackageReference`, so a
  theme change ships when a **new `Asdamir.Web` is published** (bump `<Version>` → pack → `dotnet nuget push`);
  the app then bumps its `Asdamir.Web` `PackageVersion` and re-restores. (AppManagement uses a
  `ProjectReference` in the dev repo, so it picks up theme edits immediately.)
- **NEVER re-declare `.asd-*` / `:root --asd-*` / fonts in an app's `app.css`.** That per-app copy is exactly
  what drifted (AppManagement 804 lines vs a generated app's 694, buttons diverging). If a rule is generic
  (a new button variant, a shared primitive), it goes in **`asdamir-theme.css`** (the framework), not in an
  app. An app's `app.css` carries only genuinely app-specific rules (e.g. Recon's `.mmc-candidates`).

## Shared chrome components — prefer them over hand-rolled markup
`Asdamir.Web/UI/Components` ships reusable, theme-consuming components — use them instead of re-writing the
markup + classes on every page:
- **`<AsdamirButton>`** — the button. `<AsdamirButton Variant="AsdamirButton.ButtonVariant.Primary"
  OnClick="SaveAsync">@L["Common.Save"]</AsdamirButton>` instead of `<button class="asd-btn asd-btn-primary">`.
  Variants `Default/Primary/Secondary/Ghost/Danger`, `Size` `Normal/Small`, `Disabled`, `Class` for a
  page-scoped modifier; other attributes (`autocomplete`, `title`, `aria-*`) splat onto the `<button>`. It
  renders the shared `.asd-btn` classes, so it follows the active `html[data-skin]` skin.
- **`<AsdamirPill>`** (status badge, `Tone` Neutral/Ok/Err/Warn/Info), **`<AsdamirPanel>`** (`.asd-panel`
  surface + optional `Head`/`Foot`), **`<AsdamirToolbar>`** (`.asd-toolbar` + `Actions` group),
  **`<AsdamirPageBar>`** (page title + a `List<AsdamirCrumb>` breadcrumb trail) — use these for the page
  chrome instead of `<span class="asd-pill …">` / `<div class="asd-panel">` / the pagebar boilerplate.
- Also available: `AsdamirModal`, `AsdamirGrid`, `AsdamirContentCard`, `AsdamirNotificationHost`, `AsdamirChart`,
  `AsdamirFilePicker`, `AsdamirFileUpload` (picks AND sends a file — do not hand-write the multipart request), … — reach for these before writing bespoke markup. New generic chrome → add it here
  (a shared component) + a semantic token in the theme (`--asd-success`/`--asd-warning`/`--asd-danger` exist),
  not a per-app hardcoded color.

## CSS — isolation only, no inline styles
- Styles live in a **co-located `<Component>.razor.css`** (scoped). Use **`::deep`** to reach child /
  FluentUI rendered elements.
- **NO inline `style="…"` attributes.** (AdminConsole pages drifted to ~140 inline styles — migrate to
  scoped CSS when you touch a component; never add new ones.)
- The theme palette/tokens (`:root`, `--asd-*`), `html, body`, global FluentUI element theming, and the
  `.asd-*` design system live in the **shared `_content/Asdamir.Web/asdamir-theme.css`** (above) — NOT in an
  app's `app.css`. An app's `app.css` is overrides-only.
- **Two border tokens, not one — `--asd-border-field` for anything the user OPERATES, `--asd-border-strong`
  for decoration.** A control's boundary (input, button, pager box, dropzone) must reach **≥3:1** against the
  surface behind it (WCAG 2.1 SC 1.4.11); `--asd-border-strong` is `#dee1eb` = **1.31:1** on white, so using
  it on a field makes a perfectly rendered input read as "there is no box here" (that is a real, reported
  bug, not a hypothetical). Panels/cards/table rules/modals/toasts keep `--asd-border-strong`. A new skin
  that re-tones one token **must** re-tone the other in the same block — `ThemeFieldBorderContrastTests`
  fails the build otherwise.
- **An `@onEVENT` Blazor does not know does NOT fail the build — it silently becomes a literal DOM
  attribute and the handler never fires.** `@oncompositionend` has no `[EventHandler]` in .NET 10 (while
  `@onpaste` does), and it shipped that way on every `AsdamirTextInput`. `@oninput` alone already covers
  typing, paste AND IME commit, so reach for it first. `RenderedEventAttributeGuardTests` now derives the
  allowed event names from the framework assembly and fails on any other.

## The combobox / select z-index trap (don't regress this)
FluentUI `fluent-select` / `fluent-combobox` render their dropdown **inside** the component (no portal),
so it's confined by ancestors' overflow + stacking contexts. The single source of truth is in `app.css`:
`fluent-select, fluent-combobox { position: relative; z-index: 100 }` + card-like wrappers
(`fluent-card`, `.asd-filter`, `.asd-toolbar`) use `overflow: visible; contain: none`.
- **NEVER put `z-index` (nor `position`+`z-index`) on a filter / toolbar / card wrapper that contains a
  select** — a positioned ancestor with a lower z-index creates a stacking context that *traps* the
  dropdown behind the next card. (This regressed once when `.asd-filter` had `z-index:5`.)

## FluentUI registration
- **Don't add `using Asdamir.Web.UI;`** in a Server `Program.cs` — it shadows Microsoft's
  `AddFluentUIComponents()` with the framework's no-op stub and drops `IToastService` et al. Call
  `Asdamir.Web.UI.UIExtensions.AddUIServices(...)` fully-qualified instead.

## Notifications / confirmations / loading
Use `INotificationService` (`@inject`), rendered by **one `<AsdamirNotificationHost />`** in the layout
(the generated Server's `MainLayout` already has it):
```razor
Notify.ShowSuccess("Saved.");
if (await Notify.ConfirmDangerAsync("Delete this?")) await Delete();
Notify.ShowLoading("Importing…"); /* … */ Notify.HideLoading();
```
`AsdamirNotificationHost` is FluentUI-free (works in interactive islands + MAUI). **Without a host
rendered, `ConfirmAsync`/`ConfirmDangerAsync` return `false`** (deny) — a destructive action never
proceeds un-confirmed.

## A table cell that can hold one long word
- Mark it `cell-long` (theme, Web 2.20.0+): `.asd-table td.cell-long` breaks a value with no space in it (an
  e-mail, a key, a URL, a reference) anywhere instead of widening the table past the window; inside `<code>`
  it breaks too. Leave numbers, dates, flags and the action cell alone.
- With `Columns`: `new AsdamirGridColumn<T> { …, CssClass = "cell-long" }`. With a `RowTemplate` the column's
  `CssClass` reaches only the `<th>`, so write `<td class="cell-long">` in the template. A generated CRUD page
  (Tools 2.35.1+) already does this for its text and guid fields.
- Do not add `max-width` to such a cell: a table cell ignores it when the table hands out spare width.

## Downloading a file from a page
- **Use `IFileDownloadService` (Web 2.10.0+, registered by `AddUIServices()`)** — fetch from the Gateway with
  `HttpCompletionOption.ResponseHeadersRead` and call `Downloads.DownloadAsync(response, "fallback.csv")`
  (or the `Stream` overload). The file is sent in pieces; the server never holds it.
- **NEVER** `ReadAsByteArrayAsync` + `Convert.ToBase64String` + a script call: it keeps several times the
  file in server memory and is refused outright for a large file (measured: works at 50 MB, refused at
  200 MB). No script tag and no CSP change are needed.
- Catch `FileDownloadException` (nothing was saved) and show the page's own message. The caller disposes the
  response / stream.
- **The file itself is produced in the Gateway**, not in the page: `Asdamir.Data.Export.TabularExport`
  (Data 2.7.0+) writes rows into `Response.Body` — `WriteCsvAsync` row by row for large exports,
  `WriteExcelAsync` (ClosedXML, typed cells) for what a person opens, up to `ExcelExportOptions.MaxRows`
  (default 50,000; Excel is built in memory — about 325 MB for 100,000 rows of twelve columns). Set
  `Content-Disposition` with `TabularExport.ContentDisposition(name)`.

## Components that bring their own script (chart, signature, barcode, text recognition)
`AsdamirChart`, `AsdamirSignaturePad`, `AsdamirBarcodeScanner` and `AsdamirOcrScanner` import their own
module from `_content/Asdamir.Web/js/` and load any library they need from the package. **Add no script
tag for them.** Two host conditions exist and both are reported by the component instead of failing
silently:
- **Text recognition needs `'wasm-unsafe-eval'` in `script-src`** (WebAssembly only — not `eval`). Apps from
  `asdamir new app` (Tools 2.1.3+) have it; an older app adds it in the Server's `Program.cs`.
- **Barcode and camera capture need a secure origin** and a `Permissions-Policy` that does not name `camera=()`.

## Localization & culture
User-facing strings are DB-backed — use `@L["Key"]`; see the `asdamir-localization` skill. Theme / dark
mode / culture are held in cookies / `UiState`; don't reinvent the selectors.

## Showing a time
- `row.CreatedUtc.ToDisplayTime()` (`Asdamir.Web.Localization.DisplayTime`), in a generated app, the console and package
  components alike. Never `ToLocalTime()` / `DateTime.Now` in a page: that is the server's zone (UTC in a container).
  The zone is `Display:TimeZoneId` in the Server's `appsettings.json`; without it, UTC.
- The page says which zone: `<AsdamirPageBar ShowTimeZone="true" …>` or `<AsdamirTimeZoneNote />`.
- A grid column over a time sets `IsInstant = true` (cell, search and exported file; the file's header names the zone).
- A date filter sends `DisplayTime.StartOfDayUtc(from)` and `DisplayTime.StartOfDayUtc(to.AddDays(1))`, never `from.Date`.
- Evidence (the agent ledger) shows the UTC value beside the zone's. Gate for all of this: `DisplayTimeTests`.

## A page shown for a status code
- `UseStatusCodePagesWithReExecute(…, createScopeForStatusCodePages: true)` is followed by `UseCompleteStatusPages()`
  whenever that page's layout loads data (a menu): without it the response is sent before the components have loaded.

## DON'T
- No inline `style=`; no `z-index` on a wrapper containing a select; no `using Asdamir.Web.UI;` in a host.
- Don't render more than one `<AsdamirNotificationHost />` (global overlays would collide).
- Don't hardcode user-facing text — localize it.

## A form written straight into a page (Web 2.9.0)

A panel has no inner padding (a modal body does). Do not write page CSS for a form — use the shared classes:
`asd-panel asd-panel-body asd-form` on the container, `asd-field` + `asd-field-label` per field,
`asd-field-control` on a native `select`/`input`/`textarea`, `asd-form-actions` around the buttons (a button
that is a direct child of the form column stretches across it). Grids alternate row colours on their own.
See `docs/ui-components.md` → *A form on a page, and alternating grid rows*.
