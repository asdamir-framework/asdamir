// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.CommandLine;

namespace Asdamir.Tools.Commands;

/// <summary>
/// <c>asdamir new page &lt;Name&gt; --fields "F1:type,..." [--route /customers] [--output dir] [--namespace MyApp]</c>
///
/// Produces a Blazor Web App CRUD page that mirrors the AppsList / Users pattern in
/// the admin console: FluentDataGrid + inline edit dialog + delete confirmation,
/// with [Authorize] applied and standard loading/empty/error states.
///
/// Pair with <c>asdamir new entity &lt;Name&gt; --fields ...</c> — use the same field list
/// so the generated page binds to the matching DTO. The page assumes the entity's
/// REST controller lives at <c>api/&lt;plural-lowercase&gt;</c>.
/// </summary>
public static class PageCommand
{
    public static Command Build()
    {
        var nameArg = new Argument<string>("name", "PascalCase entity name (e.g. Customer). The page is named <Name>List.razor.");

        var fieldsOpt = new Option<string>(
            new[] { "--fields", "-f" },
            description: "Comma-separated 'Name:type' list — same syntax as `new entity`. Drives the grid columns and the edit form.")
        { IsRequired = true };

        var routeOpt = new Option<string>(
            new[] { "--route", "-r" },
            description: "Page route. Defaults to '/<plural-lowercase>'.",
            getDefaultValue: () => "");

        var outputOpt = new Option<DirectoryInfo>(
            new[] { "--output", "-o" },
            description: "Output directory. Defaults to the current working directory.",
            getDefaultValue: () => new DirectoryInfo(Directory.GetCurrentDirectory()));

        var namespaceOpt = new Option<string>(
            new[] { "--namespace", "-n" },
            description: "Root namespace for generated code. Defaults to the entity name.",
            getDefaultValue: () => "");

        var policyOpt = new Option<string>(
            new[] { "--policy", "-p" },
            description: "Authorization policy applied to the page. Defaults to 'perm:<plural>.view' — the permission the page's menu seed creates and grants to the Admin role ('AdminAccess' = any signed-in user).",
            getDefaultValue: () => "");

        var iconOpt = new Option<string>(
            new[] { "--icon", "-i" },
            description: "Nav-menu icon for the generated menu row (seed_menu_<plural>.sql). Defaults to 'list'.",
            getDefaultValue: () => "list");

        var noDbOpt = new Option<bool>("--no-db",
            description: "Generate files only — in free mode, don't apply the menu/localization seed migrations. (By default they're applied via `db apply`.)",
            getDefaultValue: () => false);

        var pageCmd = new Command("page", "Generate a Blazor CRUD page (DataGrid + edit dialog + delete confirm) bound to an entity DTO.")
        {
            nameArg, fieldsOpt, routeOpt, outputOpt, namespaceOpt, policyOpt, iconOpt, noDbOpt,
        };

        pageCmd.SetHandler(async ctx => ctx.ExitCode = await Run(
            ctx.ParseResult.GetValueForArgument(nameArg),
            ctx.ParseResult.GetValueForOption(fieldsOpt) ?? "",
            ctx.ParseResult.GetValueForOption(routeOpt) ?? "",
            ctx.ParseResult.GetValueForOption(outputOpt)!,
            ctx.ParseResult.GetValueForOption(namespaceOpt) ?? "",
            ctx.ParseResult.GetValueForOption(policyOpt) ?? "",
            ctx.ParseResult.GetValueForOption(iconOpt) ?? "list",
            ctx.ParseResult.GetValueForOption(noDbOpt)));
        return pageCmd;
    }

    /// <summary>Generates the CRUD page + its menu/localization seeds and, in free mode, applies the seeds.</summary>
    /// <remarks>
    /// Returns <see cref="ExitCodes.Findings"/> when the free-mode seed apply was attempted and FAILED (the
    /// files are written; the result is negative). No connection resolving is the soft path and stays
    /// <see cref="ExitCodes.Success"/>, with the manual command printed.
    /// </remarks>
    internal static async Task<int> Run(string name, string fieldsRaw, string route, DirectoryInfo output, string nsOverride, string policy, string icon, bool noDb = false, bool restartHint = true)
    {
        if (!NameArgument.IsValid(name))
        {
            Console.Error.WriteLine(NameArgument.Explain(name, "entity name", "asdamir new page <Name> --fields <spec>"));
            return ExitCodes.Usage;
        }

        // Run from the app ROOT (no `cd src/<App>.Server` needed) — resolve the Server project from --output
        // (the .sln + src/<Server>), or use --output verbatim when it already IS the Server (backward-compat).
        var serverDir = FeatureCommand.ResolveProjectDir(output, isGateway: false);
        if (serverDir is null)
        {
            Console.Error.WriteLine("Not inside an Asdamir app (no .sln found, and this isn't a Server project). Run this from the app root or pass --output <app root or Server project>.");
            return ExitCodes.Usage;
        }
        output = new DirectoryInfo(serverDir);   // the page + dialog are written here; the seeds resolve the app root from it

        if (IsFreeModeApp(FeatureCommand.FindAppRoot(output)) && ReservedEntityNames.TryGetPermissionReason(name, out var takenReason))
        {
            Console.Error.WriteLine($"'{name}' cannot be a page of this app: {takenReason}");
            Console.Error.WriteLine("Pick a name specific to your domain (e.g. PlantSetting). Nothing was written.");
            return ExitCodes.Usage;
        }

        IReadOnlyList<FieldSpec> fields;
        try
        {
            fields = FieldSpecParser.Parse(fieldsRaw);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"Field parse error: {ex.Message}");
            return ExitCodes.Usage;
        }

        if (fields.Count == 0)
        {
            Console.Error.WriteLine("At least one field is required via --fields.");
            return ExitCodes.Usage;
        }

        if (!string.IsNullOrWhiteSpace(nsOverride) && !NameArgument.IsValidDotted(nsOverride))
        {
            Console.Error.WriteLine($"--namespace '{nsOverride}' is not a valid namespace (dot-separated PascalCase identifiers, e.g. Acme.Orders).");
            return ExitCodes.Usage;
        }

        // The route, the icon and the policy are written into a .razor file AND into SQL string literals (the
        // menu seed). Each is restricted to the characters its own grammar needs, so none can close a literal.
        if (!string.IsNullOrWhiteSpace(route) && !System.Text.RegularExpressions.Regex.IsMatch(route, @"^/?[A-Za-z0-9][A-Za-z0-9/_-]*$"))
        {
            Console.Error.WriteLine($"--route '{route}' is not a valid page route — letters, digits, '-', '_' and '/' only (e.g. /order-items).");
            return ExitCodes.Usage;
        }
        if (!string.IsNullOrWhiteSpace(icon) && !System.Text.RegularExpressions.Regex.IsMatch(icon, @"^[A-Za-z0-9_-]+$"))
        {
            Console.Error.WriteLine($"--icon '{icon}' is not a valid icon name — letters, digits, '-' and '_' only (e.g. list).");
            return ExitCodes.Usage;
        }
        if (!string.IsNullOrWhiteSpace(policy) && !System.Text.RegularExpressions.Regex.IsMatch(policy, @"^[A-Za-z0-9_.:-]+$"))
        {
            Console.Error.WriteLine($"--policy '{policy}' is not a valid policy name — letters, digits, '.', ':', '-' and '_' only (e.g. perm:orders.view).");
            return ExitCodes.Usage;
        }

        // --namespace wins; else the containing project's namespace; else (no project) the entity name.
        var ns = !string.IsNullOrWhiteSpace(nsOverride) ? nsOverride
               : NameHelper.ResolveProjectNamespace(output) is { Length: > 0 } proj ? proj
               : name;
        var plural = NameHelper.Pluralize(name);
        var pluralLower = plural.ToLowerInvariant();
        var resolvedRoute = string.IsNullOrWhiteSpace(route) ? "/" + pluralLower : route;
        if (!resolvedRoute.StartsWith('/')) resolvedRoute = "/" + resolvedRoute;

        var fieldViews = fields.Select(f => new FieldView(f)).ToList();

        // The per-page localization seed must resolve this app's AppId in AsdamirVault by the app Code.
        // `new page` doesn't take a Code, so derive it from the app root's .sln file name (the same value
        // `new app` used for dbo.Apps.Code). If we can't find one, leave a clear placeholder the dev fills.
        var (appRoot, appCode) = ResolveAppRootAndCode(output);

        // No --policy: the page asks for the permission its own menu seed creates (<plural>.view), so a user the
        // menu does not offer the page to cannot open it by typing its address either. A Server whose
        // Program.cs does not register the permission policies (generated before Tools 2.55.0) cannot answer
        // such a policy name, so there the page keeps the old "any signed-in user" policy — and says so.
        var permissionCode = pluralLower + ".view";
        var manageCode = PermissionPolicies.ManageCodeFor(permissionCode);
        var policiesRegistered = PermissionPolicies.Registered(output.FullName);
        var resolvedPolicy = policy;
        if (string.IsNullOrWhiteSpace(resolvedPolicy))
        {
            if (policiesRegistered) resolvedPolicy = "perm:" + permissionCode;
            else
            {
                resolvedPolicy = "AdminAccess";
                Console.WriteLine($"  ! {PermissionPolicies.MissingNote(permissionCode)}");
            }
        }

        var model = new
        {
            EntityName = name,
            EntityCamel = char.ToLowerInvariant(name[0]) + name[1..],
            EntityPlural = plural,
            EntityPluralLower = pluralLower,
            Namespace = ns,
            Route = resolvedRoute,
            MenuKey = MenuKeyFromUrl(resolvedRoute),
            Policy = resolvedPolicy,
            // The page's buttons (new, edit, delete) are shown to who holds this; its API refuses everybody else.
            // Not in an app without the permission policies: there every signed-in user may write.
            ManagePermission = manageCode,
            HasManagePermission = policiesRegistered,
            Icon = string.IsNullOrWhiteSpace(icon) ? "list" : icon,
            Fields = fieldViews,
            ApiPath = $"api/{pluralLower}",
            AppCode = appCode,
            GeneratedAtUtc = DateTime.UtcNow.ToString("u"),
        };

        var outputs = new[]
        {
            // The UI tier keeps its OWN DTO copy (layering rule) so the page compiles standalone —
            // it does NOT reference the Gateway's DTO. Rendered into this (Server) project's Dtos/.
            ($"Dtos/{name}Dto.cs",                         "Dto"),
            ($"Components/Pages/{plural}List.razor",       "Page"),
            ($"Components/Pages/{name}EditorDialog.razor", "PageDialog"),
        };

        var written = 0;
        var skipped = 0;
        var rows = new List<(string Layer, string Path, bool Skipped)>();

        void Emit(string templateName, string target, string display)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target)) { rows.Add((LayerOf(templateName), display, true)); skipped++; return; }
            File.WriteAllText(target, TemplateRenderer.Render(templateName, model));
            rows.Add((LayerOf(templateName), display, false)); written++;
        }

        foreach (var (relPath, templateName) in outputs)
            Emit(templateName, Path.Combine(output.FullName, relPath), relPath);

        // Menu/permission + localization seeds. Free mode (app has a free-mode management schema) → into
        // THIS app's OWN db as journaled migrations (auto-applied by `db apply`, no AppId, no AsdamirVault);
        // commercial → AppId-scoped AsdamirVault scripts under db/admin-onboarding/ (run manually).
        var isFree = IsFreeModeApp(appRoot);
        if (isFree)
        {
            var migDir = Path.Combine(appRoot!, "db", "migrations");
            var stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
            var locTarget = Path.Combine(migDir, $"V{stamp}__freemode_localize_{pluralLower}.sql");
            var menuTarget = Path.Combine(migDir, $"V{stamp}__freemode_menu_{pluralLower}.sql");
            if (AppCommand.DatabaseIsOracle(appRoot))
            {
                // The Oracle forms. The page's texts are the rows of the SQL Server seed, written as PL/SQL
                // calls (one list for both databases — OracleSeed); the menu seed has its own Oracle template.
                var locDisplay = Path.GetRelativePath(output.FullName, locTarget);
                if (File.Exists(locTarget)) { rows.Add((LayerOf("FreeModePageLocalization"), locDisplay, true)); skipped++; }
                else
                {
                    var texts = OracleSeed.Texts(OracleSeed.Rows(TemplateRenderer.Render("FreeModePageLocalization", model)));
                    Directory.CreateDirectory(Path.GetDirectoryName(locTarget)!);
                    File.WriteAllText(locTarget,
                        $"-- Free-mode page texts for the {name} page, for ORACLE — generated by `asdamir new page {name}`.\n"
                        + "--\n"
                        + "-- FREE MODE. The page title, its menu label and one label per field (tr-TR / en-US / ru-RU), written into\n"
                        + "-- THIS app's own schema through LocalizationResource_UpsertValue. The value is the English name in all three\n"
                        + "-- languages — translate it. Category 'AppPages'.\n"
                        + "SET DEFINE OFF\n\n"
                        + OracleSeed.TextBlocks(texts, category: "AppPages", updatedBy: "new-page") + "\n");
                    rows.Add((LayerOf("FreeModePageLocalization"), locDisplay, false));
                    written++;
                }
                Emit("FreeModePageMenuSeedOracle", menuTarget, Path.GetRelativePath(output.FullName, menuTarget));
            }
            else
            {
                Emit("FreeModePageLocalization", locTarget, Path.GetRelativePath(output.FullName, locTarget));
                Emit("FreeModePageMenuSeed", menuTarget, Path.GetRelativePath(output.FullName, menuTarget));
            }
        }
        else
        {
            // Land under <app-root>/db/admin-onboarding/ next to register_*.sql; fall back to the output dir.
            var locDir = appRoot is not null ? Path.Combine(appRoot, "db", "admin-onboarding") : output.FullName;
            var locTarget = Path.Combine(locDir, $"localize_{pluralLower}.sql");
            var menuTarget = Path.Combine(locDir, $"seed_menu_{pluralLower}.sql");
            // In the dialect of the vault the app registers with (recorded by `new app --vault-provider`).
            var oracle = AppCommand.VaultIsOracle(appRoot);
            Emit(oracle ? "PageLocalizationOracle" : "PageLocalization", locTarget, Path.GetRelativePath(output.FullName, locTarget));
            Emit(oracle ? "PageMenuSeedOracle" : "PageMenuSeed", menuTarget, Path.GetRelativePath(output.FullName, menuTarget));
        }

        Console.WriteLine();
        Console.WriteLine($"✓ Generated page '{name}' ({written} files{(skipped > 0 ? $", {skipped} skipped" : "")})");
        Console.WriteLine();
        OutputFormatter.PrintGroupedFiles(rows);
        Console.WriteLine();
        if (policiesRegistered)
            Console.WriteLine($"  permissions: {permissionCode} (open and read) · {manageCode} (create, change, delete) — the seed gives the Admin role both");
        if (isFree)
        {
            // Free-mode menu/localization seeds are journaled migrations in the app's OWN db/migrations —
            // auto-apply them by DEFAULT (unless --no-db), reusing `db apply` + the Gateway user-secret.
            var rootMigDir = new DirectoryInfo(Path.Combine(appRoot!, "db", "migrations"));
            var freeDbIsOracle = AppCommand.DatabaseIsOracle(appRoot);
            var freeApply = freeDbIsOracle ? "asdamir db apply --provider oracle --migrations db/migrations" : "asdamir db apply --migrations db/migrations";
            if (noDb)
                Console.WriteLine($"  --no-db: apply the menu/localization seeds with `{freeApply}`.");
            else if (DbApplyCommand.TryResolveConnectionFromApp(rootMigDir, out _) is { Length: > 0 })
            {
                Console.WriteLine("  applying the menu/localization seeds via db apply…");
                Console.WriteLine();
                var exit = freeDbIsOracle
                    ? await DbApplyCommand.RunAsync("", "localhost", "", "", "", rootMigDir, createDatabase: false, "oracle")
                    : await DbApplyCommand.RunAsync("", "localhost", "", "", "", rootMigDir, createDatabase: false);
                if (exit != 0)
                {
                    // Attempted and failed → a negative result. Returning 0 here made `new feature` print
                    // "ready" for a page whose menu row + localization keys were never written.
                    Console.Error.WriteLine($"  ✗ Menu/localization seeds NOT applied (db apply exit {exit}). The files ARE generated — fix the cause, then: {freeApply}");
                    return ExitCodes.Findings;
                }

                if (restartHint) FeatureCommand.PrintRestartHint(appRoot);   // menu/localization applied → cached at startup
            }
            else
                Console.WriteLine($"  no connection resolved — apply with `{freeApply}` (or set the Gateway ConnectionStrings:Default secret)");
        }
        else
        {
            Console.WriteLine($"  next: apply db/admin-onboarding/{{localize,seed_menu}}_{pluralLower}.sql to AsdamirVault (menu + permission + localization)");
            Console.WriteLine($"        register the 'AdminApi' HttpClient in DI · ensure the '{model.Policy}' policy is configured");
            if (string.IsNullOrEmpty(appCode))
                Console.WriteLine("        NOTE: app Code unresolved (no .sln) — set @AppCode at the top of those SQL files before running them");
            Console.WriteLine("        then restart the app — its menu/localization is cached at startup, so the new page won't appear until you do");
        }
        return ExitCodes.Success;
    }

    // Maps a template name to the human-readable layer label shown in the grouped output table.
    private static string LayerOf(string template) => template switch
    {
        "Dto" => "DTO",
        "Page" or "PageDialog" => "Page",
        "PageLocalization" or "PageLocalizationOracle" or "FreeModePageLocalization" => "Localization",
        "PageMenuSeed" or "PageMenuSeedOracle" or "FreeModePageMenuSeed" or "FreeModePageMenuSeedOracle" => "Menu+Perms",
        _ => template,
    };

    /// <summary>
    /// Derives the stable menu-label localization key from the page Url — MUST match the generated
    /// NavMenu's MenuKey() so the central menu entry resolves the same key ("/order-items" -> "Menu.OrderItems").
    /// </summary>
    private static string MenuKeyFromUrl(string url)
    {
        var parts = url.Trim('/').Split(new[] { '/', '-' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "Menu.Item";
        var slug = string.Concat(parts.Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
        return "Menu." + slug;
    }

    /// <summary>
    /// A free-mode app carries a <c>*__freemode_management_schema.sql</c> migration in its
    /// <c>db/migrations</c> folder (emitted by <c>new app --mode free</c>). Its presence is the signal to
    /// seed page menu/localization into the app's OWN DB rather than the central AsdamirVault.
    /// </summary>
    internal static bool IsFreeModeApp(string? appRoot)
    {
        if (appRoot is null) return false;
        var migDir = Path.Combine(appRoot, "db", "migrations");
        return Directory.Exists(migDir)
            && Directory.GetFiles(migDir, "*__freemode_management_schema.sql").Length > 0;
    }

    /// <summary>
    /// Resolves the app root and the app Code for the localization seed. Walks up from the output dir to
    /// the nearest ancestor that contains a <c>db/admin-onboarding</c> folder or a <c>.sln</c> file; the
    /// app Code is that <c>.sln</c>'s file name (the value <c>new app</c> wrote to <c>dbo.Apps.Code</c>).
    /// Returns (null, "") when neither marker is found — the caller then falls back to the output dir and
    /// emits a placeholder the developer fills in.
    /// </summary>
    private static (string? AppRoot, string AppCode) ResolveAppRootAndCode(DirectoryInfo output)
    {
        for (var dir = output; dir is not null; dir = dir.Parent)
        {
            var sln = dir.GetFiles("*.sln").FirstOrDefault();
            var hasOnboarding = Directory.Exists(Path.Combine(dir.FullName, "db", "admin-onboarding"));
            if (sln is not null)
                return (dir.FullName, Path.GetFileNameWithoutExtension(sln.Name));
            if (hasOnboarding)
                return (dir.FullName, "");
        }
        return (null, "");
    }

    /// <summary>
    /// View model for one field as rendered in the .razor template — adds form-input
    /// metadata (FluentTextField / FluentNumberField / FluentCheckbox / date picker) so
    /// the template doesn't have to branch on type strings.
    /// </summary>
    public sealed record FieldView(
        string Name,
        string CamelCase,
        string CSharpType,
        bool IsNullable,
        bool IsRequired,
        string InputKind,   // "text" | "number" | "bool" | "date" | "guid"
        string DefaultExpr, // e.g. "string.Empty", "0", "false", "DateTime.UtcNow", "Guid.Empty"
        int NumberDecimals) // fraction digits for AsdamirNumberInput: 0 for int/long, 2 for decimal/double
    {
        public FieldView(FieldSpec f) : this(
            f.Name,
            f.CamelCase,
            f.CSharpType,
            f.IsNullable,
            f.IsRequired,
            ResolveInputKind(f.CSharpType),
            ResolveDefault(f.CSharpType, f.IsNullable),
            ResolveNumberDecimals(f.CSharpType))
        { }

        /// <summary>
        /// How a number of this field is shown in the list, in the reader's culture: a whole number with group
        /// separators, a decimal with two to four places. The column is <c>DECIMAL(18,4)</c>, so printing the raw
        /// value showed every price with four places (<c>119,0000</c>).
        /// </summary>
        public string DisplayFormat => NumberDecimals == 0 ? "N0" : "#,0.00##";

        private static string ResolveInputKind(string cs) => cs.TrimEnd('?') switch
        {
            "string" => "text",
            "int" or "long" or "decimal" or "double" => "number",
            "bool" => "bool",
            "DateTime" => "date",
            "Guid" => "guid",
            _ => "text",
        };

        // AsdamirNumberInput takes decimal/int/long (nullable variants); Decimals controls the display.
        // Integer types show 0 fraction digits (matching FluentNumberField); decimal defaults to 2.
        // NOTE: double/float are NOT bindable to AsdamirNumberInput (it rejects them at runtime because
        // binary floating point can't hold exact decimals) — a double field is a framework edge that
        // should use decimal instead; the value here (2) is only a display default if that changes.
        private static int ResolveNumberDecimals(string cs) => cs.TrimEnd('?') switch
        {
            "int" or "long" => 0,
            _ => 2,
        };

        private static string ResolveDefault(string cs, bool nullable)
        {
            if (nullable) return "null";
            return cs switch
            {
                "string" => "string.Empty",
                "int" => "0",
                "long" => "0L",
                "decimal" => "0m",
                "double" => "0d",
                "bool" => "false",
                "DateTime" => "DateTime.UtcNow",
                "Guid" => "Guid.Empty",
                _ => "default!",
            };
        }
    }

}
