# UI Components

**Package:** `Asdamir.Web` · **Namespace:** `Asdamir.Web.UI`

## Introduction

`Asdamir.Web` is a **Blazor Razor Class Library** built on **Microsoft FluentUI** that provides enterprise UI building blocks — a feature-rich data grid, dialogs, charts, exports, notifications and several specialized inputs — plus theming and a set of UI services.

## Registration

```csharp
builder.Services.AddFluentUIComponents();   // FluentUI primitives
builder.Services.AddUIServices();           // dialog/notification/export/loading/theme services
builder.Services.AddUICharts();             // Chart.js interop
```

In `_Imports.razor`:

```razor
@using Asdamir.Web.UI.Components
```

## Component catalogue

| Component | Purpose |
|---|---|
| `DataGrid` | Enterprise grid: sorting, paging, deterministic column templates, CSP-clean JS module |
| `Dialog` | Modal dialogs and confirmations (FluentUI) |
| `Chart` | Line / bar / area / pie / doughnut / scatter charts drawn with the bundled Chart.js — self-contained (see [Charts](#charts-asdamirchart)) |
| `Notification` | Toast / inline notifications |
| `ContentCard` | Consistent card/section layout |
| `DataExporter` | Export grids to **Excel** (ClosedXML), **PDF** (SkiaSharp) and **CSV** |
| `IntPhone` | International phone input (libphonenumber-validated). Country names and messages resolve through `IComponentLocalizer` when the host registers one (`Country.*`, `IntPhone.Error.*`) and are English otherwise |
| `BarcodeScanner` | Camera barcode scanning with the bundled Quagga reader — self-contained (see [Barcode scanner](#barcode-scanner-asdamirbarcodescanner)) |
| `OCR` | Read the text in an image or a camera photo, in the browser, with the bundled Tesseract engine — English, Turkish, Russian (see [Text recognition](#text-recognition-asdamirocrscanner)) |
| `SignaturePad` | Draw a signature with mouse, pen or finger; undo/redo, templates, PNG / SVG / PDF export — self-contained (see [Signature pad](#signature-pad-asdamirsignaturepad)) |
| `FilePicker` | General-purpose file picker: drop zone with native drag & drop (no JS interop), `Accept`/`MaxFileSize` gates, hands the `IBrowserFile` to the caller. Its texts resolve through `IComponentLocalizer` (`FilePicker.*`, Web 2.13.0+) and are English otherwise |
| `AsdamirTextInput` | **Isolation** text field — native `<input>` + design tokens, no FluentUI dependency; `InputBase<string?>` form integration, typing/paste character filter, `MaxLength`, `InputType` |
| `AsdamirNumberInput<T>` | **Isolation** numeric field — culture-aware `type="text"` entry (`decimal`/`int`/`long`), no FluentUI dependency; `ToEven` rounding, `Min`/`Max`, wheel-safe |
| `AsdamirSelect<TOption>` | **Isolation** drop-down — native `<select>` + design tokens, no FluentUI dependency; generic `TOption` with `OptionText`/`OptionValue` projections, string `@bind-Value` (works with `@bind-Value:after`), `Placeholder`, `Disabled`, attribute splat |
| `AsdamirTextArea` | **Isolation** multi-line field (replaces `FluentTextArea`) — native `<textarea>` + design tokens, no FluentUI dependency; `InputBase<string?>` form integration (`@bind-Value`), `Rows`, `MaxLength`, `Label`/`Placeholder`, `Disabled`/`ReadOnly`, attribute splat |
| `AsdamirSwitch` | **Isolation** toggle (replaces `FluentSwitch`) — accessible native checkbox `role="switch"` drawn as a track+knob + design tokens, no FluentUI dependency; bool `@bind-Value` (works with `@bind-Value:after`), `Label` **or** `ChildContent` caption, `Disabled` |
| `AsdamirCheckbox` | **Isolation** checkbox (replaces `FluentCheckbox`) — native `<input type="checkbox">` + design tokens, no FluentUI dependency; bool `@bind-Value` **or** explicit `Value`/`ValueChanged` (works with `@bind-Value:after`), `Label` **or** `ChildContent` caption, `Indeterminate`, `Disabled` |
| `AsdamirDatePicker` | **Isolation** date field (replaces `FluentDatePicker`) — native `<input type="date">` + design tokens, no FluentUI dependency; `DateTime?` `@bind-Value` (works with `@bind-Value:after`; cleared → `null`), fixed ISO `yyyy-MM-dd` on the wire (locale only affects display), `Label`, `Min`/`Max`, `Disabled`, attribute splat |
| `AsdamirRadioGroup` + `AsdamirRadio` | **Isolation** radio group (replaces `FluentRadioGroup`/`FluentRadio`) — native `<input type="radio">` children sharing one group `name` (auto-guid, or explicit `Name`) via a cascading context, no FluentUI dependency; group takes string `@bind-Value` **or** explicit `Value`/`ValueChanged`, `Disabled`, `Class`; each `AsdamirRadio` has a required `Value`, `ChildContent` label, own `Disabled` |
| `AsdamirStack` | **Isolation** flex layout (replaces `FluentStack`) — native `<div class="asd-stack">`, no FluentUI dependency; `Orientation`, axis-aware `HorizontalAlignment`/`VerticalAlignment`, `HorizontalGap`/`VerticalGap`, `Wrap`, `Reversed`, `Width` (all mapped to `.asd-stack-*` classes + CSS vars, no inline style) |
| `AsdamirMessageBar` | **Isolation** status bar (replaces `FluentMessageBar`) — native `<div class="asd-messagebar">`, no FluentUI dependency; `Intent` (Info/Success/Warning/Error → color rail + tint + icon), plain-text `Title`, `AllowDismiss` (default true) with a `Dismissed` callback |
| `AsdamirLabel` | **Isolation** typographic label (replaces `FluentLabel`) — semantic `h1..h6`/`p`/`span` element + `.asd-label-*` class, no FluentUI dependency; `Typo` (H1–H6/Body/Subject → the matching element so a heading stays a real heading), optional `Weight` |
| `AsdamirSpacer` | **Isolation** flex spacer (replaces `FluentSpacer`) — native `<div class="asd-spacer">`, no FluentUI dependency; grows to push flex siblings apart (`flex: 1`), or a fixed gap when `Width` is set |
| `AsdamirAnchor` | **Isolation** link-button (replaces `FluentAnchor`) — native `<a class="asd-btn">`, no FluentUI dependency; `Href` + `Appearance` (Accent → `.asd-btn-primary`, Neutral → outline `.asd-btn`) |
| `Menu` | Navigation menu bound to the menu service |
| `ErrorBoundaryEx` | Error boundary with friendly fallback |
| `AsdamirThemeProvider` | Design-theme facade — drives the design system's accent + light/dark tokens from the active skin; callers never see FluentUI (see below) |
| `AuditTrail`, `ErrorMonitoring`, `Hangfire`, `Outbox`, `PermissionManager`, `Users`, … | Admin building blocks reused by the AdminConsole |

## FluentUI v5: two things a host's `App.razor` needs (Web 3.0)

```razor
<link rel="stylesheet" href="@Assets["_content/Microsoft.FluentUI.AspNetCore.Components/Microsoft.FluentUI.AspNetCore.Components.bundle.scp.css"]" />
<link rel="stylesheet" href="@Assets["_content/Asdamir.Web/asdamir-theme.css"]" />
…
<body no-fuib-style>
```

- **The stylesheet link, before the Asdamir theme.** FluentUI v5 is no longer part of the app's own `<App>.styles.css`.
- **`no-fuib-style` on `<body>`.** Without it FluentUI adds page-wide styles after start: the body is fixed to the window's
  height, so a long page cannot be scrolled, and headings, links and tables are restyled.

A generated app has both, and `asdamir app doctor` reports an app that lacks one.

## Isolation facades — keep callers off `Microsoft.FluentUI.*`

Several `Asdamir.Web/UI/Components` types are **facades**: they wrap a FluentUI component (or service) *inside* the framework so **calling code never references `Microsoft.FluentUI.*`**. When FluentUI ships a breaking major (v5 removes/renames these), the migration is a handful of facade files instead of every page — the callers (AppManagement pages/layouts and every generated app) are untouched.

### A form on a page, and alternating grid rows (Web 2.9.0)

**Alternating rows.** Every table the framework renders (`.asd-table` — `AsdamirGrid`, and any table you write
with that class) tints every second row. The tint is derived from the active skin's own tokens, so it follows
light and dark skins; a hovered or selected row still stands out. Nothing to enable. Lay out a row's buttons
inside a wrapper (`<td><div class="asd-rowactions">…</div></td>`) — a `<td>` styled `display: flex` is no longer a
table cell, and the row's bottom border breaks at that column.

**The icon of a row button comes from the package (Web 2.24.0).** `<button type="button" class="asd-iconbtn danger"
aria-label="…" title="…"><AsdamirRowIcon Name="RowIcon.Delete" /></button>`. `RowIcon` names the actions (view, edit,
toggle, delete, roles, password, sign out, retry …); a page does not draw its own, so one action looks the same
everywhere. `asdamir audit lint` checks it (AUD014).

**A form written straight into a page.** A panel has no inner padding of its own (a modal's body does), so a
form placed in a page's panel sits flush against the edge unless you pad it. Use the shared pieces instead of
writing page CSS:

```razor
<div class="asd-panel asd-panel-body asd-form">
    <label class="asd-field">
        <span class="asd-field-label">@L["Report.Period"]</span>
        <select class="asd-field-control" @bind="_periodId" autocomplete="off">…</select>
    </label>
    <div class="asd-form-actions">
        <AsdamirButton Variant="AsdamirButton.ButtonVariant.Primary" OnClick="RunAsync">@L["Common.Save"]</AsdamirButton>
    </div>
</div>
```

| Class | For |
|---|---|
| `asd-panel-body` | Inner padding for a panel whose content is not a table. |
| `asd-form` (`asd-form-wide`) | A vertical form, capped at a readable width (or not). |
| `asd-field`, `asd-field-label`, `asd-field-hint`, `asd-field-error` | One labelled field. |
| `asd-field-control` (+ `.invalid`) | A native `select` / `input` / `textarea`, bounded by the field border token. |
| `asd-form-actions` | The button row — keeps a button from stretching across the form. |

### `AsdamirThemeProvider` — the design-theme facade

Hands the accent and the light/dark mode to FluentUI's theme service, and owns the whole skin→accent-hex map + the light/dark decision, reading the `data-skin` / `data-bs-theme` attributes `App.razor` stamps on `<html>`. Render it once (usually behind a layout-local `AppTheme` alias):

```razor
<AsdamirThemeProvider />
```

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `DefaultAccent` | `string` | `#6b58cc` | Accent used before the first client read and when the active skin has no map entry. |
| `SkinAccents` | `IReadOnlyDictionary<string,string>?` | `null` (built-in map) | Optional override of the skin→accent map (keys matched case-insensitively). |

**No host script (Web 2.8.1+).** The component reads those attributes through the package's own module
(`_content/Asdamir.Web/js/asdamir-theme.js`), which it imports itself. Up to 2.8.0 it called a global,
`window.asdGetAttr`, that the host's `App.razor` had to define — in a host that did not, the first render
threw. A generated app's `App.razor` still defines that global; it is unused from 2.8.1 on and harmless. Place
the component in the statically rendered part of the page (a layout, or `App.razor`): it carries its own
interactive render mode.

**Why a facade:** FluentUI v5 removed `FluentDesignTheme`. The move to its theme service (Web 3.0) happened *inside* this component; `AppTheme.razor` in every app stayed `<AsdamirThemeProvider />`.

### `AsdamirAppProviders` — the overlay-providers facade

Wraps the four FluentUI overlay providers (toast, dialog, tooltip, message bar) behind one component. Render it once near the end of a layout instead of listing the individual providers:

```razor
<AsdamirAppProviders />                                  @* all four *@
<AsdamirAppProviders Dialog="false" Tooltip="false" />   @* auth screen: toast + message bar only *@
```

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Toast` | `bool` | `true` | Render the toast provider. |
| `Dialog` | `bool` | `true` | Render the dialog provider. |
| `Tooltip` | `bool` | `true` | Render the tooltip provider. |
| `MessageBar` | `bool` | `true` | Render the message-bar provider. |
| `MessageBarSection` | `string` | `app` | The section name FluentUI v5 asks for when a message bar is shown. |

Each provider is opt-out so a layout keeps its exact set; an unused provider is a harmless empty overlay region.

### Toast / dialog facade services

For code that needs to raise a FluentUI toast or a framework dialog directly, inject the Asdamir-owned interfaces instead of FluentUI's `INotificationService` / `IDialogService` — both are registered by `AddUIServices()`:

```csharp
@inject Asdamir.Web.UI.Services.IAsdamirToastService Toast
Toast.ShowSuccess(L["Saved"].Value);   // ShowSuccess / ShowError / ShowInfo

@inject Asdamir.Web.UI.Services.IAsdamirDialogService Dialogs
await Dialogs.ShowInfoAsync(title, message);
```

> Prefer `IAsdamirNotificationService` + `<AsdamirNotificationHost />` (below) for app notifications — it is FluentUI-free and works in MAUI. The toast/dialog facades exist for the few framework components (Login, the route-authorization notice) that use FluentUI's toast/dialog directly; the facades keep those callers off `Microsoft.FluentUI.*`.

**Why facades:** FluentUI v5 replaced its toast service and changed its dialog service; only these three files changed.

### `AsdamirSpinner` — the loading-spinner facade

The indeterminate loading spinner. Every "loading…" placeholder on a page uses it:

```razor
@if (_loading) { <AsdamirSpinner /> }
```

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| *(splatted attributes)* | `aria-label`, `class`, `title`, … | — | Any attribute splats onto the underlying ring; none required — the default matches the former parameterless spinner. |

Since Web 3.0 it is drawn by the component's own CSS in the theme's accent and needs no FluentUI service; `Class` and any other attribute go to its root element.

### `AsdamirButton` — the button facade (all buttons go through it)

`AsdamirButton` renders the shared `.asd-btn` design-system markup and is now the **only** button component in the framework's UI — the last raw `<FluentButton>` usages (auth screens, session/access dialogs, the generated payment page) were migrated to it. Map FluentUI's `Appearance` to `Variant`:

| FluentUI `Appearance` | `AsdamirButton.Variant` |
|---|---|
| `Accent` | `Primary` |
| `Neutral` / `Outline` | `Default` |
| `Stealth` | `Ghost` |

It gained a **`Loading`** parameter (inline spinner + auto-disable) that mirrors `FluentButton.Loading`, so busy submit buttons carry over cleanly:

```razor
<AsdamirButton Type="submit" Variant="AsdamirButton.ButtonVariant.Primary" Loading="@_isSubmitting">
    @L["Login.Submit"]
</AsdamirButton>
```

For a full-width button use a `Class` (page/scoped CSS `width:100%`), never an inline `Style` — inline styles are gated (AUD013).

## UI services

`AddUIServices()` registers, among others: `IDialogService`-style dialogs, `IAsdamirNotificationService`, `IExportService` (Excel/PDF/CSV), `LoadingService`, `IGlobalSearchService` and `ThemeService`.

### Notifications, confirmations & loading (`IAsdamirNotificationService`)

`IAsdamirNotificationService` raises events; the dependency-light **`<AsdamirNotificationHost />`** renders them (toasts, confirmation dialogs, a loading overlay, action toasts). Drop **one** host in your layout — the generated app's `MainLayout` already includes it:

```razor
<AsdamirNotificationHost />   @* its title and buttons come in the user's language (Confirm.* keys, Web 2.13.0+) *@
```

```csharp
@inject IAsdamirNotificationService Notify

Notify.ShowSuccess("Saved.");                          // toast
if (await Notify.ConfirmDangerAsync("Delete this?"))   // awaits the user's choice
    await Delete();
Notify.ShowLoading("Importing…"); /* … */ Notify.HideLoading();
```

The host is FluentUI-free, so it works inside a Blazor Web App interactive island and the MAUI Blazor-Hybrid app. **Without a host rendered, `ConfirmAsync`/`ConfirmDangerAsync` return `false`** (deny) — a destructive action never proceeds un-confirmed.

**Accessibility.** An **error** toast is rendered with `role="alert"` (assertive — a screen reader interrupts to announce it); success and info toasts are `role="status"` (polite). `AsdamirModal` is a labelled dialog (`role="dialog"`, `aria-modal`, `aria-labelledby` its title): it **takes focus when it opens** and **Escape closes it**, through the same path as the ✕ button and the backdrop click.

### Knowing when a grid's data leaves (`IGridExportObserver`, Web 2.22.0)

`AsdamirGrid` hands its data to the user in five ways: a copy to the clipboard, a print, and a CSV, Excel or
PDF file. Register one `IGridExportObserver` and it is told after each of them — for every grid of the app,
with nothing to wire on a page:

```csharp
builder.Services.AddScoped<IGridExportObserver, MyExportAudit>();

public sealed class MyExportAudit(IMyAuditTrail trail) : IGridExportObserver
{
    public Task ExportedAsync(GridExportNotice notice, CancellationToken ct = default)
        => trail.WriteAsync("data.export", notice.FileName, notice.Format, notice.RowCount);
}
```

`GridExportNotice` carries the format (`copy`, `print`, `csv`, `excel`, `pdf`), the number of rows handed
over, the grid's `ExportFileName`, its sheet name and the exported column titles. The row count is `null`
when the file was written by the page's own `ExportProvider` (server mode): the grid never held those rows.
The observer is called after the export succeeded and on the server, so the user's browser cannot skip it;
an export that was refused (too many rows) or failed is not reported. An exception the observer throws is
logged as a warning and does not undo the export — the data has already left. Optional: with no observer
registered nothing changes.

### File download from a page (`IFileDownloadService`, Web 2.10.0)

A page of the UI tier fetches a file from its API with the user's token, server side — the browser holds no
token, so a plain link to the API does not work. `IFileDownloadService` hands such a file to the browser
**without holding it in the server's memory**: the content is read a piece at a time and sent over the
page's circuit as it is read.

```razor
@inject Asdamir.Web.UI.Services.IFileDownloadService Downloads
@inject IHttpClientFactory Http

@code {
    private async Task ExportAsync()
    {
        // ResponseHeadersRead: without it the HTTP client reads the whole body into memory first.
        using var response = await Http.CreateClient("AdminApi")
            .GetAsync("gateway/reports/42/export", HttpCompletionOption.ResponseHeadersRead);
        try
        {
            await Downloads.DownloadAsync(response, fallbackFileName: "report.csv");
        }
        catch (FileDownloadException ex)
        {
            // nothing was saved; ex.Message says why
        }
    }
}
```

| | |
| --- | --- |
| `DownloadAsync(HttpResponseMessage, fallbackFileName, ct)` | The name comes from `Content-Disposition` (`filename*` first, then `filename`), the type from `Content-Type`, the size from `Content-Length`. An answer that is not a success throws — an error body is never saved as the file |
| `DownloadAsync(Stream, fileName, contentType, ct)` | From the stream's current position to its end. A stream that can seek announces its length |
| Registration | Part of `AddUIServices()` — a generated app already calls it. No script tag: the service imports `_content/Asdamir.Web/js/asdamir-download.js` itself |
| Script policy | Works under `script-src 'self'`; the file is offered through an object URL, which needs no extra directive in a generated app's policy |
| File name | The last path segment only; control characters and `< > : " / \ | ? *` are removed; letters of any language are kept; at most 150 characters, extension kept (`FileDownloadName.Sanitize`) |
| Who closes what | The caller owns the stream and the response (`using`). The service reads to the end and closes neither |
| When it returns | After the browser received every byte and was told to save the file |
| Failure | `FileDownloadException`, and **nothing is saved**: the source failed or ended early, the browser received a different number of bytes than announced or than were read, the answer was an error, or the connection was lost. Cancelling the token throws `OperationCanceledException`. What the user does in the browser's own save dialog is not reported |
| Size | No limit of its own, and the circuit's message size limit does not apply (the content travels in pieces of 32 KB). The **browser** holds the whole file in memory before saving it |

Measured (2026-12-05, headless Chromium, one machine; the server's live memory after a forced collection,
growth over the idle page): **50 MB — +0.1 to +1.4 MB, 0.3 s; 200 MB — +0.3 to +0.8 MB, 1.1 s.** The same
50 MB as bytes + base64 text in one script call: +317 MB while the text is built, +1.47 GB after the call,
0.8 s; at 200 MB that way does not work at all (`The JSON value of length 279620305 is too large`).

Do not write the base64 version (`ReadAsByteArrayAsync` + `Convert.ToBase64String` + a script call): it
keeps several times the file in memory per download and stops working at a size between 50 MB (works)
and 200 MB (refused) — where exactly was not measured.

### Producing the file in the API (`TabularExport`, Data 2.7.0+)

The file a page downloads is produced where the data is — in the API tier. `Asdamir.Data.Export.TabularExport`
writes rows straight into the answer, as CSV or as an Excel workbook:

```csharp
[HttpGet("gateway/orders/export")]
public async Task Export([FromQuery] string format, CancellationToken ct)
{
    string[] headers = ["No", "Customer", "Total", "Created"];
    IAsyncEnumerable<IReadOnlyList<object?>> rows = _orders.StreamForExportAsync(ct);   // read as it is written

    if (format == "xlsx")
    {
        Response.ContentType = TabularExport.ExcelContentType;
        Response.Headers.ContentDisposition = TabularExport.ContentDisposition("Orders.xlsx");
        await TabularExport.WriteExcelAsync(Response.Body, headers, rows, new ExcelExportOptions { SheetName = "Orders" }, ct);
    }
    else
    {
        Response.ContentType = TabularExport.CsvContentType;
        Response.Headers.ContentDisposition = TabularExport.ContentDisposition("Orders.csv");
        await TabularExport.WriteCsvAsync(Response.Body, headers, rows, ct);
    }
}
```

| | CSV | Excel |
| --- | --- | --- |
| Written | Row by row, as the rows are read | Built in memory, then written; a failure leaves the answer untouched |
| Memory (12 columns, measured) | Does not grow: 500,000 rows, +0 MB, 0.6 s, 85 MB file | 10,000 rows +57 MB · 100,000 rows +325 MB, 2.2 s · 250,000 rows +602 MB · 500,000 rows +1 GB, 10.6 s, 40 MB file |
| Row limit | None | `ExcelExportOptions.MaxRows`, default 50,000; one row more throws `ExportTooLargeException` before anything is written. A worksheet holds 1,048,575 at most |
| Values | Text, quoted (RFC 4180); numbers in the invariant culture; UTF-8 with a byte-order mark | Numbers, dates and booleans stay typed; a column that held one kind gets its format. A `decimal` column shows the places its values carry (Data 2.8.0); a `decimal` a spreadsheet number cannot hold exactly is never rounded (see below) |
| Text starting with `=`, `+`, `-`, `@` | Prefixed with `'` so a spreadsheet does not run it (`Asdamir.Core.Export.CsvCell`, the same rule the grid's CSV uses) | Stored as text — never a formula |
| Look | — | Bold header band that stays in view, a filter, columns fitted to the first 200 rows |

Use Excel for what a person opens and reads, CSV for large exports — and when the row count is not known in
advance, catch `ExportTooLargeException` before the answer has started (it is thrown before the first byte)
and answer with a message that offers CSV. `ContentDisposition(name)` writes the name in both spellings, so
letters outside ASCII reach `IFileDownloadService` intact. A text longer than 32,767 characters is cut to
that length in Excel (a cell cannot hold more); a `DateTimeOffset` is written in UTC.

**Amounts (Data 2.8.0).** A spreadsheet stores a number as an IEEE 754 double — about 15 significant digits —
so a `decimal(19,4)` at the top of its range (`123456789012345.6789`) would be stored, and shown, as
`123456789012346`. Such a value is written as a **text** cell, digit for digit; set
`ExcelExportOptions.UnrepresentableDecimals = UnrepresentableDecimal.Refuse` to fail the export with
`ExportPrecisionException` (row, column, value) instead. A text cell shows exactly what was written, while
the number cells beside it are shown in the reader's Excel language: by default the text is invariant and
ungrouped (`123456789012345.6789`, the same everywhere and parseable back); set
`ExcelExportOptions.TextCulture` (Data 2.9.0) when the readers share one language — with `tr-TR` it reads
`123.456.789.012.345,6789`, every digit kept.

A column of decimals is formatted with the places its values carry (`0.0003` shows as `0.0003`, not `0.00`),
up to ten — **one format per column**, from the most places any value in it carries, so the decimal
separators line up: in a column holding `1234.5678`, `0.01` shows as `0.0100`. A column holding a `double`
keeps two. Set a column's format yourself with `options.NumberFormats[columnIndex] = "#,##0.0000"`; for at
least two places and at most four, without trailing zeros, use `"#,##0.00##"` (`0.01` → `0.01`,
`1234.5678` → `1,234.5678`). The grid's Excel export uses the same writer and behaves the same.

**Several sheets in one file.** `TabularExport.WriteExcelWorkbookAsync(stream, sheets, options, ct)` writes one
worksheet per `ExcelSheet(name, headers, rows, numberFormats)` — a report's summary, matches and exceptions in
one workbook. `MaxRows` counts the rows of all sheets together (the workbook is built in memory as a whole);
a name used twice gets " (2)".

### A cell with markup — a status pill, a link (`AsdamirGridColumn.Template`, Web 2.16.0)

Export, copy and print exist only on a grid with `Columns`: they read each column's `Value`. A cell that needs
more than text sets the column's `Template`; the data stays `Value`.

```razor
new() { Title = L["Field.Run.Status"], Value = r => r.Status, Sortable = true, SortKey = "status",
        Template = r => @<span class="asd-pill @(r.Failed ? "err" : "ok")">@L[$"Run.Status.{r.Status}"]</span> },
new() { Title = L["Field.Run.File"], Value = r => r.FileName,
        Template = r => @<a href="@($"/runs/{r.Id}")">@r.FileName</a> },
```

- The template decides only how the cell **looks**. Search, sort, CSV / Excel / PDF, copy and print use
  `Value` — a file carries `Failed`, never the pill's markup. `Display` and `Mono` are not used for a templated
  cell; `CssClass` still is. `RowActions` keeps its own column beside templated ones.
- A grid given only `HeaderTemplate` / `RowTemplate` has nothing to export by, so it shows **no export button**
  — also when `ShowExport` or an `ExportProvider` is set. It logs one warning saying so (category
  `Asdamir.Web.UI.Components.AsdamirGrid`). Move the cells into `Columns` with a `Template` each.
- `Columns` together with `RowTemplate` also works: the header, sort and export come from the columns and every
  cell from the row template, which must then keep the columns' order. Prefer `Template`, which cannot drift.
  A column's `CssClass` then reaches **only the header** — the row template draws its own `<td>`, so put the
  class there.
- **A long value with no space in it** (an e-mail, a key, a URL, a JSON preview) widens its column until the
  table runs past the window. Give such a column `CssClass = "cell-long"` (Web 2.20.0): it breaks anywhere, also
  inside `<code>`. `wrap` breaks only at spaces. Keep numbers, dates and status
  words unwrapped.

### A column of times (`AsdamirGridColumn.IsInstant`)

```razor
new() { Title = L["Field.Run.Started"], Value = r => r.StartedUtc, IsInstant = true, Sortable = true },
```

`Value` stays the UTC time as stored. The cell and the search show it in the application's zone
([the setting](fundamentals/localization.md#the-time-zone-of-what-is-shown)) as `InstantFormat` says
(`dd.MM.yyyy HH:mm:ss` when not set); CSV, Excel, PDF, copy and print hold the same time under the header
`Started (Europe/Berlin)`. A `Template` or `Display` still decides how the cell looks. Leave `IsInstant` off for a business
date. A file written by an `ExportProvider` is the API's and is not touched.

`<AsdamirPageBar ShowTimeZone="true" …>` or `<AsdamirTimeZoneNote />` tells the reader which zone the page's times are in
(`TimeZone.Note`, `Times: {0}`).

### A grid over an API result (`AsdamirGrid` server mode, Web 2.14.0; copy and print, Web 2.15.0)

`Items` holds every row in memory. For a list read from an API page by page, give the grid an
`ItemsProvider` instead: it asks for **one page at a time** and shows that page and the total.

```razor
<AsdamirGrid @ref="_grid" TItem="OrderRow" ItemsProvider="LoadAsync" ExportProvider="ExportAsync"
             PageSize="25" ShowExport="true" Columns="_columns" />

@code {
    private AsdamirGrid<OrderRow>? _grid;
    private readonly List<AsdamirGridColumn<OrderRow>> _columns =
    [
        new() { Title = L["Field.Order.No"], Value = o => o.No, Sortable = true, SortKey = "no" },
        new() { Title = L["Field.Order.Total"], Value = o => o.Total, Sortable = true, SortKey = "total" },
    ];

    // GridRequest: Offset, Count, Search, SortKey, SortDescending — map SortKey to a column; never interpolate it.
    private async Task<GridPage<OrderRow>> LoadAsync(GridRequest r, CancellationToken ct)
    {
        var page = await Api.GetOrdersAsync(r.Offset, r.Count, r.Search, r.SortKey, r.SortDescending, ct);
        return new GridPage<OrderRow>(page.Rows, page.Total);
    }

    // The WHOLE result under the current search and sort, written by the API with TabularExport.
    private async Task<GridExportFile> ExportAsync(GridExportRequest r, CancellationToken ct)
    {
        var response = await Api.ExportOrdersAsync(r.Format, r.Search, r.SortKey, r.SortDescending, ct);
        if (response.StatusCode == HttpStatusCode.RequestEntityTooLarge) throw new GridExportTooLargeException();
        return new GridExportFile(await response.Content.ReadAsStreamAsync(ct), r.Format == GridExportFormat.Excel ? "Orders.xlsx" : "Orders.csv",
            response.Content.Headers.ContentType?.ToString() ?? "application/octet-stream");
    }
}
```

- Paging, search and sort go to the provider. Search waits `SearchDelay` (300 ms) after the last keystroke, and
  a newer request cancels an older one — a slow answer to an old search never replaces the newer page.
- The first page is read when the grid first renders; a parent re-rendering does not read again. After the
  user applies a filter of the page's own (a status, a date range — the grid's search box off), call
  `_grid.ReloadFromFirstPageAsync()` (Web 2.17.0): a new result starts at its first page, with the search and
  sort kept. After a saved or deleted row, call `_grid.ReloadAsync()` — it keeps the page the user is on (and
  moves to the last page when that one no longer exists).
- A column sorts in server mode only when it has a `SortKey`; its title is localized text, not a name an API
  can sort by.
- **Export is the whole result, never the page on screen.** CSV and Excel come from `ExportProvider`; without
  one the menu has no file items (a file of 25 rows out of 200,000 would be silently incomplete). Throw
  `GridExportTooLargeException` when the API refuses Excel for size (`ExportTooLargeException`): the grid says
  so and offers the same export as CSV. Pass the limit (`new GridExportTooLargeException(maxRows)`) and the
  message names it — "more than 50,000 rows" (`Grid.Export.TooLargeRows`, Web 2.18.0); without it the message
  names no number (`Grid.Export.TooLarge`).
- **Copy and print are the whole result too** (Web 2.15.0). They read it from `ItemsProvider` under the current
  search and sort — asking for one row more than the limit, and again from where an answer ended when the
  provider returns fewer rows than asked (an API capping its page size). `CopyPrintRowLimit` (default 5,000)
  is the most they take: above it nothing is copied or printed in part — the grid says so and, with an
  `ExportProvider`, offers CSV. A read that fails, or stops short of the total, is shown as a failure, never
  as a shorter copy. PDF is in-memory mode only (the API tier has no PDF writer).
- A copy, print or file export that fails shows "The export could not be completed." (`Grid.Export.Failed`).
- A failed read shows "The list could not be loaded." (`Grid.LoadFailed`) — not "No records", which would be a
  different answer. Since Web 2.17.0 the footer stays empty then; before, it said "No records" beside the
  failure.

### The grid's own text (`AsdamirGrid`)

Since Web 2.12.0 every text the grid shows — the search label and placeholder, the empty row, the action
column's header, the export button and its menu, the refresh and pager tooltips, the footer's "1–25 of 37"
and the export sheet name — comes from the host's `IComponentLocalizer` under a `Grid.*` key
(`Grid.Search`, `Grid.SearchPlaceholder`, `Grid.Empty`, `Grid.Actions`, `Grid.Export`, `Grid.ExportTitle`,
`Grid.Copy`, `Grid.Print`, `Grid.Refresh`, `Grid.Sheet`, `Grid.FirstPage`, `Grid.PrevPage`, `Grid.NextPage`,
`Grid.LastPage`, `Grid.GoToPage`, `Grid.Footer.Empty`, `Grid.Footer.Range`; and for server mode, copy and
print `Grid.LoadFailed`, `Grid.Export.TooLarge`, `Grid.Export.TooLargeRows`, `Grid.Export.AsCsv`, `Grid.Export.Failed`,
`Grid.CopyPrint.TooLarge`). A page needs to pass none of them. **An app does not seed them:** a commercial
app inherits them from the control plane's global rows (every managed app reads them, also one registered
before they existed), and `asdamir new app --mode free` writes them into the app's own seed. An app seeds a
`Grid.*` key only to word it differently. A value a page does pass (`EmptyText="…"`, `RefreshTitle="…"`) still wins; a host without a component
localizer, or one with no row for a key, shows English. `Grid.Footer.Range` takes the first row, the last row
and the total as `{0}`, `{1}`, `{2}`. Generated apps and the console already register the localizer and get
the keys in three languages (see [Localization](fundamentals/localization.md#text-of-the-frameworks-own-components)).

Before 2.12.0 these were Turkish defaults and the footer had no parameter, so an app showed "Kayıt yok" and
"… kayıt" in every language. Upgrade note: a host with **no** component localizer now shows English where
it showed Turkish; register one, or pass the texts.

### The shared dialogs' and the file picker's text

Since Web 2.13.0 the same holds for the confirmation dialog `AsdamirNotificationHost` shows (`Confirm.Title`,
`Confirm.Cancel`, `Confirm.Ok`), the close / dismiss buttons of `AsdamirModal`, `AsdamirToaster` and
`AsdamirMessageBar` (`Component.Close`, `Component.Dismiss` — what a screen reader announces) and
`AsdamirFilePicker` (`FilePicker.Title`, `.DragOver`, `.Processing`, `.Remove`, `.TooLarge`, `.TypeNotAllowed`;
the last two take the limit or the extension as `{0}`). They were English for every app: a Turkish generated
app's confirmation dialog read "Confirm / Cancel / OK". A value the page passes (`CancelText="…"`,
`Title="…"`) still wins.

### `AsdamirFileUpload`: choose a file and send it (Web 2.19.0+)

`AsdamirFilePicker` chooses a file and stops there. A page that uploads then writes the same six steps: keep
the selected file and drop it when it is removed, show a busy state, build the multipart request, read the
answer, empty the picker after an accepted upload and keep the file after a refused one, and remove the last
message when another file is chosen. `AsdamirFileUpload` does all of them except one — **what the answer
means stays with the page**.

```razor
<AsdamirFileUpload Url="api/statements"
                   ClientFactory="AuthedApiAsync"
                   MaxFileSize="20_000_000" Accept=".csv,.xlsx"
                   Fields="@(new Dictionary<string, string> { ["source"] = _source })"
                   CanUpload="@(() => _source is null ? L["Upload.ChooseSource"].Value : null)"
                   OnResponse="ReadAnswerAsync"
                   OnSelectionChanged="@(_ => _result = null)" />

@code {
    private async Task ReadAnswerAsync(HttpResponseMessage response)
        => _result = response.IsSuccessStatusCode ? L["Upload.Accepted"].Value : await response.ToUserMessageAsync(L);
}
```

| Parameter | Meaning |
|---|---|
| `Url` (required) | where the file is posted; relative to the client's base address |
| `ClientFactory` (Web 2.19.1+) | asked for the `HttpClient` **at the moment of sending, every time**; wins over the two below. **Use this in a generated app**: pass the page's `AuthedApiAsync`, which reads the access token from the session per call |
| `Client` / `HttpClientName` | a fixed `HttpClient`, or the name of one in `IHttpClientFactory` (null = its default). Whatever authorizes it is what it carried when the page rendered — a token copied then is expired an hour later. For an API that needs no per-call authorization |
| `OnSending` (Web 2.19.1+) | called with the request just before it is sent, every time: add what must be current and is not on the client (`Accept-Language` after the user changed language) |
| `MaxFileSize` (required, bytes) | **one number for both checks**: the picker refuses a larger choice and the stream that is sent stops there. Keep it equal to the API endpoint's own limit |
| `Accept`, `Title`, `Hint`, `Disabled` | passed to the picker |
| `FieldName` (`file`), `Fields` | the file's form field, and other fields sent with it |
| `CanUpload` | asked before sending: return a message to stop (shown, nothing sent) or null |
| `AutoUpload` | send as soon as a file is chosen; no button |
| `ClearOnSuccess` (true) | empty the picker after a success status |
| `OnResponse` | the answer, any status, **while it is open** — read it here; the component disposes it |
| `OnSelectionChanged` | the user chose a file (its name) or has none any more (null). Not raised when the picker is emptied after an accepted upload: the page has just been handed that answer |
| `OnFailed` | no answer at all (network); the component shows `FileUpload.Failed` and keeps the file |

- The body is **streamed**: the file is read from the browser in pieces as it is sent and is never held in the
  server's memory. Measured in a browser with a 5 MB file whose hash the API returned.
- A refused upload (any non-success status) keeps the file selected, so the user corrects what the answer
  named and sends again. When a non-success answer nevertheless ENDS the upload ("this file was uploaded
  before", answered as `409`), the page empties the picker itself: `@ref` the component and call `Clear()`
  (Web 2.19.1+; it does not raise `OnSelectionChanged`).
- The component adds no authorization of its own. A failure of `ClientFactory` or `OnSending` is reported like
  a request that got no answer (`OnFailed`, the file stays).
- A missing `Url` or a `MaxFileSize` of 0 throws when the page renders — a mistake of the page, not a message
  for its user.
- Texts: `FileUpload.Upload`, `FileUpload.Failed` (seeded in three languages, like every component text).

### `AsdamirFilePicker`: what the page is told, and when

The picker chooses and checks a file (`Accept`, `MaxFileSize`); it does not read or send it. The page gets
the file from `OnFileSelected` and owns the upload.

| Event | Raised when |
|---|---|
| `OnFileSelected(IBrowserFile)` | a chosen or dropped file passes the checks — also a second one, which replaces the first |
| `OnCleared` | the picker stops holding a file the page was given: the user presses × on the card, **or chooses another file that is refused** (wrong type, too large) while one was selected (Web 2.18.1+) |

A page keeps the file it was given until `OnCleared`, and drops it there. Before Web 2.18.1 a refused second
choice removed the card and showed the error but raised nothing: the page still held the first file, and its
upload button sent a file the user no longer saw. A refused choice with no file selected raises nothing, and
neither does `Clear()` (the page called it). **Read the file before calling `Clear()`** — clearing recreates
the native input, and a file handed out earlier cannot be read afterwards.

Since Web 2.18.0 the error boundary (`AsdamirErrorBoundary`, `ErrorBoundary.*`) and the security components —
`AuthorizeView`, `AuthenticationGuard`, `AccessDenied`, `AccessDeniedInfo`, `RedirectToLogin` — do too
(`Component.AccessDenied`, `.SignIn`, `.SignInRequired`, `.GoHome`, `.GoBack`, …, `AccessDeniedInfo.*`). They
were Turkish (or English) for every app. `AccessDeniedInfo`'s `Title` and `Subtitle` default to the localized
text; a value the page passes still wins, and its lockout line gives the wait as `h:mm:ss`. `AuthorizeView`
now tells a signed-out user to sign in (it used to say "no permission").

**Still in one language** (recorded, and a build gate refuses any new literal word in a component's markup):
the signature pad, the retry monitor, the security dashboard and the scheduler monitor. Pass your own texts
where they take parameters.

### Grid export, copy and print (`AsdamirGrid`)

**The PDF** is an A4 landscape table: the title, the header band on every page, text that wraps, page numbers. It is drawn with
[SkiaSharp](https://github.com/mono/SkiaSharp) (MIT; no licence to buy, whatever the size of the company) and the Inter font
embedded in the package, so Turkish and Russian text needs no font on the server; Windows, macOS and Linux (Alpine too) work
without an extra package. A letter Inter does not have (Chinese, an emoji) is drawn with a font of the server when it has one, and
as an empty box otherwise. Arabic and Hebrew are not shaped: use Excel or CSV for them. The package leaves SkiaSharp's debugger
symbols and rarely used processors (riscv64, loongarch64, Android's bionic) out of your output; `AsdamirKeepAllSkiaSharpAssets=true`
in the project keeps them. Publishing with `-r linux-x64` (or your system) copies one native library instead of ten.

Since Web 2.10.1 the files of the export menu (CSV, Excel, PDF) leave through `IFileDownloadService`
(above) instead of as base64 text in one script call; a host that registered `IExportService` by hand,
without `AddUIServices()`, keeps the old way.

Since Web 2.11.1 the grid's Excel file is written by the same code as `TabularExport.WriteExcelAsync`
(one writer, compiled into both packages): typed cells, one format per column, a header row that stays in
view, a filter. A grid title Excel cannot use as a sheet name (more than 31 characters, or one of
`: \ / ? * [ ]`) is cleaned instead of failing the export, a cell longer than 32,767 characters is cut, and a
`DateTimeOffset` is a date in UTC. The rows are those the grid holds; the file is built in memory.

`AsdamirGrid`'s Copy / Print / Download actions load the package's own ES module, `_content/Asdamir.Web/js/asdamir-grid.js`, on first use (an export click — never at render). A host therefore needs **no script tag and no global functions** for the grid; the module is a real file served under `script-src 'self'`, so it works under an enforced CSP. The other package scripts live beside it under `_content/Asdamir.Web/js/` — including `auth-guard.js`, the back-button guard imported by `AuthenticationGuard`.

### Signature pad (`AsdamirSignaturePad`)

```razor
<AsdamirSignaturePad OnSignatureValidated="OnSigned" />

@code {
    private void OnSigned(AsdamirSignaturePad.SignatureValidationResult r)
    {
        // r.SignerName, r.SignerTitle, r.SignerOrganization, r.SignatureDate, r.Purpose, r.StrokeCount
    }
}
```

The pad draws with mouse, pen or touch and keeps the signature as **strokes**, not pixels: undo and redo are exact, the SVG export is real vector paths, and the drawing survives the fullscreen toggle. **PNG** and **SVG** export the signature alone on a white background; **PDF** is a one-page A4 document with the signature and, when filled in, the signer / title / organization / date / purpose lines beneath it (rendered by the browser, so non-Latin names come out right). *Validate & Save* asks for the signer's details, downloads that PDF and raises `OnSignatureValidated`. Templates are stored in the browser's `localStorage` — they are a per-browser convenience, not server data.

Like the grid, the pad imports its own module — `_content/Asdamir.Web/js/asdamir-signature.js` — so a host needs **no script tag**, and it runs under an enforced `script-src 'self'`. `AsdamirRetryMonitor`'s and `SecurityDashboard`'s export buttons use the same mechanism (`asdamir-download.js`).

> A drawn signature is an image of a gesture. It is **not** an electronic signature in the legal sense — nothing here binds it to a document or proves who drew it. Use it where a visual acknowledgement is enough.

### Charts (`AsdamirChart`)

```razor
<AsdamirChart TItem="Sale" Series="_series" Title="Sales" Height="320px"
              Options="@(new AsdamirChart<Sale>.ChartOptions { DefaultType = AsdamirChart<Sale>.ChartType.Bar })" />

@code {
    private sealed record Sale(string Month, double Amount);

    private readonly List<AsdamirChart<Sale>.ChartSeries<Sale>> _series =
    [
        new() { Name = "Revenue", Data = [new("Jan", 120), new("Feb", 340)], XSelector = s => s.Month, YSelector = s => s.Amount },
    ];
}
```

The package **bundles Chart.js** (v4.4.9, MIT — see `_content/Asdamir.Web/js/THIRD-PARTY-NOTICES.txt`) and the component loads it through its own module, `_content/Asdamir.Web/js/asdamir-chart.js`, from your application's origin. A host needs **no script tag and no CDN allowance**, and it works under an enforced `script-src 'self'`. If the library cannot be loaded the component shows an error note with a *Retry* button rather than an empty box.

**Date axes.** With `UseTimeScale = true` the X values are sent as labels formatted with `DateFormat` (default `MMM dd`, current culture) on a category axis — evenly spaced points, in the order given. A proportional time axis needs a Chart.js date-adapter library, which the package does not carry.

### Language of component text

The components below carry their own text (buttons, messages, country names). They show it in the
application's language when the host registers a component localizer — `asdamir new app` does (Tools 2.1.5+) —
and in English otherwise. See [Localization → Text of the framework's own components](fundamentals/localization.md#text-of-the-frameworks-own-components).

### Barcode scanner (`AsdamirBarcodeScanner`)

```razor
<AsdamirBarcodeScanner OnDetected="OnCode" OnError="OnScannerError" />

@code {
    private void OnCode(string code) { /* look the item up */ }
    private void OnScannerError(string reason) { /* denied | nocamera | unsupported | library | failed */ }
}
```

The package **bundles the Quagga reader** (v0.12.1, MIT — see `_content/Asdamir.Web/js/THIRD-PARTY-NOTICES.txt`) and the component loads it through its own module, `_content/Asdamir.Web/js/asdamir-barcode.js`, from your application's origin. A host needs **no script tag**, and it works under an enforced `script-src 'self'`.

| Parameter | Meaning |
|---|---|
| `OnDetected` | Raised with each decoded code. A code that stays in view is reported **once**, and again only after a different code or a 1.5-second pause. |
| `OnError` | Raised when the scanner cannot start, with the reason. The component also shows a message under the viewport. |
| `Readers` | Formats to read, as Quagga reader names. Default: `code_128_reader`, `ean_reader`, `ean_8_reader`. List only the formats you expect — fewer formats means fewer misreads. |
| `Width` / `Height` | Viewport size in pixels (default 640 × 360). |

Things to know:

- **The camera needs a secure origin** — `https://` or `localhost`. Elsewhere the browser offers no camera and the component reports `unsupported`.
- **A `Permissions-Policy` that names `camera=()` switches the camera off for the page.** The framework's default policy does not; if you tightened `Security:Headers:PermissionsPolicyValue`, allow `camera=(self)` on pages that scan.
- **One scanner is live at a time per page.** Starting a second one stops the first.
- **Stop releases the camera** (the browser's camera indicator goes off); so does leaving the page.
- Button text and messages resolve through `IComponentLocalizer` when the host registers one (keys `BarcodeScanner.Action.Start` / `.Stop`, `BarcodeScanner.Error.Denied` / `.NoCamera` / `.Unsupported` / `.Library` / `.Failed`) and fall back to English otherwise.
- 1D barcodes only — no QR codes.

### Text recognition (`AsdamirOcrScanner`)

```razor
<AsdamirOcrScanner Language="tur" OnTextExtracted="OnText" OnError="OnOcrError" />

@code {
    private void OnText(string text) { /* use the recognised text */ }
    private void OnOcrError(string reason) { /* policy | engine | filetype | filesize | upload | denied | nocamera | unsupported | failed */ }
}
```

The user picks an image (PNG, JPEG, BMP, GIF or WebP, up to 10 MB) or photographs a document with the device's camera, presses *Read text*, and gets the text, the lines with their confidence and position, and a JSON export.

**Recognition runs in the browser.** The package bundles Tesseract.js 7.0.0, its WebAssembly engine and the language data (Apache-2.0 — see `_content/Asdamir.Web/js/THIRD-PARTY-NOTICES.txt`) under `_content/Asdamir.Web/js/ocr/`, and the component loads them from your application's origin. Nothing is fetched from a CDN and **the image is not sent to a recognition service**. (Like any file chosen in a Blazor Server app, the image does travel to your own server — that is how `OnImageProcessed` can hand you its bytes.)

**Your script policy must allow WebAssembly.** The engine is a WebAssembly module, which a Content-Security-Policy has to permit explicitly: add **`'wasm-unsafe-eval'`** to `script-src`. Despite the name it allows compiling WebAssembly only — it does **not** allow `eval()` or running strings as script. Apps generated by `asdamir new app` (Tools 2.1.3 and later) carry it; in an app generated earlier, add it to the policy in the Server's `Program.cs`:

```
script-src 'self' 'nonce-…' 'wasm-unsafe-eval'
```

Without it the component does not hang: it shows a message naming the missing directive and raises `OnError("policy")`.

| Parameter | Meaning |
|---|---|
| `Language` | `eng`, `tur` or `rus` — the three languages whose data ships in the package. Default: from the current UI culture (Turkish, Russian, otherwise English). The user can change it in the picker. |
| `OnTextExtracted` | Raised with the text after each reading — an empty string when the image holds no text. |
| `OnImageProcessed` | Raised after each reading with the bytes of the image that was read. |
| `OnError` | Raised with the reason when something cannot be done; the component also shows a message. |
| `ShowConfiguration` / `ShowPreview` / `ShowResults` | Hide the language picker, the image preview, or the result tabs (to present the result yourself). |
| `ApiEndpoint` / `ApiKey` | **Not used.** Kept so existing markup compiles. |

Things to know:

- **Choose the right language.** Turkish text read as English comes back without ş, ğ, ı — the English data does not contain those letters.
- **First use downloads the engine and one language** from your own server: about 4 MB for the engine and 2–3 MB per language, cached by the browser afterwards. The package itself is about 12 MB larger for carrying them.
- **Quality follows the picture.** Clean, straight, well-lit print reads well; handwriting, skewed photos and low-resolution scans do not. Check the confidence figure before trusting a result.
- **No PDF or TIFF.** Convert a document page to an image first.
- The camera needs a secure origin and a `Permissions-Policy` that does not switch it off — the same conditions as the barcode scanner above.
- Button text and messages resolve through `IComponentLocalizer` when the host registers one (keys under `Ocr.*`) and fall back to English otherwise.

### CSV export and formula injection

CSV produced by `IExportService` (and the grid's CSV download) neutralises cells a spreadsheet would evaluate as a formula: a **text** cell starting with `=`, `+`, `-`, `@` (or their full-width forms `＝＋－＠`), TAB, CR or LF is prefixed with a single quote (`'`), which makes Excel, LibreOffice and Google Sheets treat it as text. Two things are deliberately left alone: typed numeric values, and text made up only of an optional sign, digits, `.`/`,` separators and spaces (`-12.50`, `+90 532 123 45 67`) — prefixing those would deface every negative amount and phone number in an export.

The grid's **Copy** follows the same rule (Asdamir.Web after 2.22.2): what is copied is pasted into a spreadsheet, so a
text that would run as a formula gets the `'`, and a line break or TAB inside a cell becomes a space.

## Framework UI Components (FluentUI-isolation inputs)

`AsdamirTextInput` and `AsdamirNumberInput<T>` are **isolation** form fields: a native `<input>` styled with the shared design tokens, deliberately **not** wrapping any FluentUI component. Binding to them keeps consumer code free of a `Microsoft.FluentUI.*` dependency while staying visually consistent (same tokens, focus/hover/disabled, error display, label alignment) with the FluentUI fields alongside. Both derive from Blazor's `InputBase<TValue>`, so `Value` / `ValueChanged` / `ValueExpression` flow through the ambient `EditContext` and DataAnnotations validation works with zero extra wiring (put a `<DataAnnotationsValidator/>` in your `EditForm`). No JS interop is used anywhere in either component.

All user-facing text (`Label`, `Placeholder`) is an **English-defaulted parameter** — a framework component cannot assume a DB-seeded localization key exists, so the caller passes `@L["…"]` values in. On a validation error the field sets `aria-invalid="true"`, links `aria-describedby` to a `role="alert"` message, and renders the message below; the `<label for>` associates the label to the input for full keyboard/screen-reader use.

### `AsdamirTextInput`

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Value` / `ValueChanged` / `ValueExpression` | `string?` | — | Two-way binding (`@bind-Value`); `ValueExpression` drives EditContext/DataAnnotations |
| `MaxLength` | `int` | `0` (none) | Max characters — enforced by the native `maxlength` **and** re-clamped component-side (a paste can exceed the attribute) |
| `AllowedCharacter` | `Func<char,bool>?` | `null` (all) | Caller-supplied per-character predicate; the component runs it over **typing AND paste/IME** runs. The caller owns the RULE, the component owns the plumbing — no format regex is baked into the framework |
| `InputType` | `string` | `text` | `text` / `password` / `email` / `tel` / `search` / `url`; a non-text type throws (numbers → `AsdamirNumberInput`) |
| `Disabled` / `ReadOnly` | `bool` | `false` | Disabled = greyed + inert; ReadOnly = value shown, not editable |
| `Required` | `bool` | `false` | Renders the label asterisk + native `required`/`aria-required`; cosmetic + native (enforcement via a DataAnnotations `[Required]`) |
| `Class` | `string?` | `null` | Extra class(es) on the **root wrapper** (`.asd-textinput`) so a width/layout class (`asd-form-w`, `u-w-160`) sizes the whole field |
| `Label` / `Placeholder` | `string?` | `null` | Localized text passed by the caller |
| `Immediate` | `bool` | `false` | `true` commits each keystroke; `false` commits on change/blur |
| `@attributes` | — | — | Additional attributes (e.g. `autocomplete`) splat onto the `<input>` |

```razor
<AsdamirTextInput @bind-Value="model.Code"
                  Label="@L["Field.Order.Code"]"
                  MaxLength="12"
                  AllowedCharacter="ch => char.IsLetterOrDigit(ch)"
                  autocomplete="off" />
```

### `AsdamirNumberInput<TValue>`

`TValue` is constrained to `decimal` / `int` / `long` (nullable variants allowed). **`double`/`float` are rejected at runtime** with a clear `NotSupportedException` — binary floating point cannot represent decimal money exactly, and exact decimal capture is the whole point of a numeric entry field.

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Value` / `ValueChanged` / `ValueExpression` | `TValue` | — | Two-way binding (`@bind-Value`); drives EditContext/DataAnnotations |
| `Decimals` | `int` | `2` | Fraction digits shown/rounded to, using `MidpointRounding.ToEven` (banker's rounding) |
| `Min` / `Max` | `decimal?` | `null` | Inclusive bounds; a committed value is clamped into range |
| `AllowNegative` | `bool` | `false` | When `false`, a leading minus is stripped |
| `MaxIntegerDigits` | `int` | `0` (none) | Caps digits before the separator as the user types |
| `ShowGroupSeparator` | `bool` | `false` | Show the thousands separator in the committed display (always tolerated on parse) |
| `Disabled` / `ReadOnly` | `bool` | `false` | As above |
| `Required` | `bool` | `false` | Renders the label asterisk + native `required`/`aria-required` |
| `Class` | `string?` | `null` | Extra class(es) on the **root wrapper** (`.asd-numinput`) so a width class (`u-w-120`, `u-w-160`) sizes the whole field |
| `Label` / `Placeholder` | `string?` | `null` | Localized text passed by the caller |
| `Immediate` | `bool` | `false` | Commit on keystroke vs. change/blur (re-formatting only ever happens on commit, so the caret is stable while typing) |
| `@attributes` | — | — | Additional attributes splat onto the `<input>` |

```razor
<AsdamirNumberInput TValue="decimal" @bind-Value="model.UnitPrice"
                    Label="@L["Field.OrderItem.UnitPrice"]"
                    Decimals="2" Min="0" MaxIntegerDigits="9" />
```

**Why `type="text"` + `inputmode="decimal"`, NOT `type="number"`.** A native `type="number"` input (1) reinterprets the decimal separator per the **browser's** locale, not the app culture — a `tr-TR` user typing `1234,56` against an `en-US` browser silently loses the fraction; (2) ignores `maxlength`; (3) lets the **mouse wheel** change the value; (4) accepts `e`/`+`/`-` and scientific notation. `AsdamirNumberInput` instead uses `type="text"` + `inputmode="decimal"` (mobile numeric keypad) and a controlled, **culture-aware** parse/format we own: the decimal separator comes from `CultureInfo.CurrentCulture.NumberFormat`, the group separator is tolerated on parse, and the wheel is neutralized with Blazor's `@onwheel:preventDefault` (an attribute directive, not inline JS — no CSP concern). Filtering covers **both** typing and paste/IME so a pasted `$1,299.99` (or an IME commit) is sanitized the same as keystrokes.

**Why these are not FluentUI wrappers (isolation).** Both components carry **zero** `Microsoft.FluentUI.*` references — they render a native `<input>` and read only the shared `--asd-*` / Fluent-2 design tokens. The goal is to let consumer code (generated apps, AppManagement pages) bind to a framework field **without** taking a dependency on the FluentUI component API, so the FluentUI surface can evolve (or be swapped) behind the framework boundary without touching every page. Visually they sit alongside the FluentUI fields unchanged: same tokens, same focus ring/hover, same error treatment, same label alignment.

## Theming

Themes ship as CSS (`light`, `dark`, `high-contrast`) with design tokens; `ThemeService` switches them at runtime. Static assets are served as **static web assets** (no embedded-resource manifest needed).

### Border tokens — decorative vs. interactive (they are NOT interchangeable)

There are two border tokens and picking the wrong one is an accessibility defect, not a taste question:

| Token | Use it for | Contrast rule |
| ----- | ---------- | ------------- |
| `--asd-border-strong` | **Decorative structure** — panel/card outlines, table rules, modal and toast edges, dividers | none (it is a tone, not a boundary) |
| `--asd-border-field` | **The boundary of anything the user operates** — text/number inputs, buttons, pager boxes, the grid search, file dropzones, the signature pad | **≥ 3:1** against the adjacent surface (WCAG 2.1 SC 1.4.11) |

`--asd-border-strong` is `#dee1eb`, which is **1.31:1** on white. Used as a control boundary it is one rounding error away from invisible — a correctly rendered login field was reported as "the input box does not render" for exactly this reason. Every skin that re-tones `--asd-border-strong` **must** re-tone `--asd-border-field` in the same block; `ThemeFieldBorderContrastTests` fails the build if a declared value drops below 3:1 against its own block's `--asd-surface`, or if a skin overrides one token without the other.

## See also

- [Localization](fundamentals/localization.md) · [Web Security](web-security.md)
