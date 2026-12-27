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
using System.CommandLine.Invocation;

namespace Asdamir.Tools.Commands;

/// <summary>
/// <c>asdamir new app [Name] [--server-name N] [--api-name N] [--database D] [--db-server S]
///                      [--connection-string CS] [--gateway-url U] [--output dir] [--namespace ns]
///                      [--local-feed dir] [--yes]</c>
///
/// Generates a STANDALONE app that runs on its own but consumes the framework's features
/// (error handling, auth/JWT validation, localization, UI) from the Asdamir.* packages via DI —
/// it does NOT re-implement them and does NOT copy the management schema into its own database.
///
/// Identity &amp; management (apps / users / roles / permissions / menus) live in AsdamirVault and
/// are administered from the AppManagement control plane; this app only VALIDATES the JWT that
/// AppManagement issued. Its OWN database holds only its business data (starts with one demo table;
/// grow it with `asdamir new entity`).
///
///   &lt;Name&gt;/
///   ├── &lt;Name&gt;.sln, Directory.Packages.props, Directory.Build.props, nuget.config, .gitignore, README.md
///   ├── src/&lt;ServerProject&gt;/   Blazor Web App — cookie session; login delegates to AppManagement
///   ├── src/&lt;GatewayProject&gt;/  REST API — AddGlobalExceptionHandling + JWT validation + Health
///   ├── tests/                    bUnit + WebApplicationFactory smoke tests
///   └── db/migrations/            demo schema/seed only (V*__schema.sql = DemoItems)
///
/// When args are omitted and the console is interactive, the core inputs are prompted; `--yes`
/// (or redirected stdin) accepts defaults silently (CI).
/// </summary>
public static class AppCommand
{
    public static Command Build()
    {
        var nameArg = new Argument<string>("name", () => "",
            "PascalCase application name (e.g. GeneratedApp). Solution name + project-name prefix. Prompted when omitted.")
        { Arity = ArgumentArity.ZeroOrOne };

        var outputOpt = new Option<DirectoryInfo>(new[] { "--output", "-o" },
            description: "Parent directory under which '<Name>/' will be created. Defaults to the current directory.",
            getDefaultValue: () => new DirectoryInfo(Directory.GetCurrentDirectory()));
        var namespaceOpt = new Option<string>(new[] { "--namespace", "-n" },
            description: "Root namespace. Defaults to the app name.", getDefaultValue: () => "");
        var localFeedOpt = new Option<string>(new[] { "--local-feed" },
            description: "Absolute path to a local NuGet feed for locally-packed Asdamir.* packages.", getDefaultValue: () => "");
        var frameworkVersionOpt = new Option<string>(new[] { "--framework-version" },
            description: "Override the Asdamir.Core/Data/Web/Payments pin (single version for all). Defaults to the published baseline. Use with --local-feed to build against a locally-packed pre-release (e.g. the scaffold smoke).",
            getDefaultValue: () => "");
        var serverNameOpt = new Option<string>(new[] { "--server-name" },
            description: "Blazor (Server) project name. Defaults to '<Name>.Server'. Prompted when omitted.", getDefaultValue: () => "");
        var apiNameOpt = new Option<string>(new[] { "--api-name" },
            description: "REST API (Gateway) project name. Defaults to '<Name>.Gateway'. Prompted when omitted.", getDefaultValue: () => "");
        var databaseOpt = new Option<string>(new[] { "--database" },
            description: "SQL Server database name for this app's own (business) data. Defaults to the app name.", getDefaultValue: () => "");
        var dbServerOpt = new Option<string>(new[] { "--db-server" },
            description: "SQL Server host (for the default connection string). Defaults to 'localhost'.", getDefaultValue: () => "");
        var connStringOpt = new Option<string>(new[] { "--connection-string" },
            description: "Full connection string override. A password-bearing string is NOT written to appsettings.json — a user-secrets command is printed instead.", getDefaultValue: () => "");
        var gatewayUrlOpt = new Option<string>(new[] { "--gateway-url" },
            description: "Base URL the Server uses to reach this app's Gateway. Defaults to 'https://localhost:7001/'.", getDefaultValue: () => "");
        var adminEmailOpt = new Option<string>(new[] { "--admin-email" },
            description: "Email of the app's starter admin (seeded into AsdamirVault scoped by AppId). Defaults to admin@<name>.local.", getDefaultValue: () => "");
        var adminPasswordOpt = new Option<string>(new[] { "--admin-password" },
            description: "Password for the starter admin (only its PBKDF2 hash is seeded; the password is printed once). Defaults to a generated one.", getDefaultValue: () => "");
        var yesOpt = new Option<bool>(new[] { "--yes", "-y" },
            description: "Non-interactive: accept every default without prompting (CI).", getDefaultValue: () => false);
        var modeOpt = new Option<string>(new[] { "--mode" },
            description: "'commercial' (default) — identity/menus/permissions/localization/config live CENTRALLY in AsdamirVault and are managed from AppManagement. 'free' — self-contained: those management tables are emitted into the app's OWN database (single-tenant), so the app needs no AppManagement.",
            getDefaultValue: () => "commercial");
        var billingOpt = new Option<bool>(new[] { "--billing" },
            description: "Opt-in: scaffold an end-user billing/payment page. Adds a Payment page (Server) plus the billing menu/permission/localization seeds. In commercial mode (Model A) the Gateway proxies gateway/billing/* → AppManagement and the billing data + Paddle secret live centrally in AsdamirVault; in free mode (Model B) the Gateway serves billing LOCALLY from the app's OWN DB via the Asdamir.Payments package (LocalDbBillingStore + payment rails + webhook). Default off: without it the app is unchanged.",
            getDefaultValue: () => false);
        var noSecretsOpt = new Option<bool>(new[] { "--no-secrets" },
            description: "Skip auto-configuring the Gateway's dev user-secrets (CSPRNG Jwt:Key [free mode] / the app's service key App:ServiceKeyPem [commercial] + Security:EncryptionKey + ConnectionStrings:Default). By default `new app` writes them so the app is run-ready; pass this to manage secrets yourself.",
            getDefaultValue: () => false);
        var dbOpt = new Option<string>(new[] { "--db" },
            description: "The database product of the app's OWN database: 'sqlserver' (default) or 'oracle' (Oracle Database 23ai and later; both modes). With oracle the app's schema, the background-run store and every `new entity` migration are written as PL/SQL, the Gateway uses Asdamir.Data.Oracle, and in commercial mode --vault-provider defaults to oracle too. An Oracle database is a schema that already exists: pass --connection-string \"User Id=…;Password=…;Data Source=//host:1521/service\" to have the migrations applied.",
            getDefaultValue: () => "sqlserver");
        var vaultProviderOpt = new Option<string>(new[] { "--vault-provider" },
            description: "Commercial mode: the database product the AsdamirVault of your AppManagement runs on — 'sqlserver' (default) or 'oracle'. It decides the form of db/admin-onboarding/register_<app>.sql, which is run against that vault (for Oracle: asdamir db apply --provider oracle). The app's own database is chosen with --db. Default: sqlserver, or oracle when --db is oracle.",
            getDefaultValue: () => "");
        var noDbOpt = new Option<bool>(new[] { "--no-db" },
            description: "Skip creating the database + applying migrations. By default (when a SQL password was supplied) `new app` runs `db apply --create-database` so the app is ready to run; pass this to scaffold files only (offline / CI / review-first).",
            getDefaultValue: () => false);

        var appCmd = new Command("app", "Generate a standalone Asdamir app (Server + Gateway + tests + sln + demo DB) that consumes the framework via DI and is managed from AppManagement.")
        {
            nameArg, outputOpt, namespaceOpt, localFeedOpt, frameworkVersionOpt,
            serverNameOpt, apiNameOpt, databaseOpt, dbServerOpt, connStringOpt, gatewayUrlOpt,
            adminEmailOpt, adminPasswordOpt, yesOpt, modeOpt, billingOpt, noSecretsOpt, noDbOpt, vaultProviderOpt, dbOpt,
        };

        // ctx.ExitCode, never Environment.Exit — see ExitCodes. Environment.Exit kills the process from
        // inside the handler, skipping the rest of the invocation pipeline and making the command
        // untestable: a contract test that drives the real parse-and-invoke path gets its whole session
        // aborted instead of a code to assert on.
        appCmd.SetHandler(async (InvocationContext ctx) =>
        {
            var r = ctx.ParseResult;
            ctx.ExitCode = await Run(new RawInputs(
                Name: r.GetValueForArgument(nameArg),
                Output: r.GetValueForOption(outputOpt)!,
                NsOverride: r.GetValueForOption(namespaceOpt) ?? "",
                LocalFeed: r.GetValueForOption(localFeedOpt) ?? "",
                FrameworkVersion: r.GetValueForOption(frameworkVersionOpt) ?? "",
                ServerName: r.GetValueForOption(serverNameOpt) ?? "",
                ApiName: r.GetValueForOption(apiNameOpt) ?? "",
                Database: r.GetValueForOption(databaseOpt) ?? "",
                DbServer: r.GetValueForOption(dbServerOpt) ?? "",
                ConnString: r.GetValueForOption(connStringOpt) ?? "",
                GatewayUrl: r.GetValueForOption(gatewayUrlOpt) ?? "",
                AdminEmail: r.GetValueForOption(adminEmailOpt) ?? "",
                AdminPassword: r.GetValueForOption(adminPasswordOpt) ?? "",
                Yes: r.GetValueForOption(yesOpt),
                Mode: r.GetValueForOption(modeOpt) ?? "commercial",
                Billing: r.GetValueForOption(billingOpt),
                NoSecrets: r.GetValueForOption(noSecretsOpt),
                NoDb: r.GetValueForOption(noDbOpt),
                VaultProvider: r.GetValueForOption(vaultProviderOpt) ?? "",
                Db: r.GetValueForOption(dbOpt) ?? "sqlserver"));
        });
        return appCmd;
    }

    /// <summary>
    /// The options of <c>new app</c> that take one of a fixed set of values, with those values — each one a
    /// different app. The command refuses any other value from this list, and the test project reads the same
    /// list to ask that every pair of values a user can type is generated, built and has the generated app's
    /// own tests run by some test (<c>NewAppOptionPairsGateTests</c>): a value added here is uncovered until a
    /// test claims it.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string[]> Choices = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["--mode"] = ["commercial", "free"],
        ["--db"] = ["sqlserver", "oracle"],
        ["--vault-provider"] = ["sqlserver", "oracle"],
    };

    private static bool IsChoice(string option, string value)
        => Choices[option].Contains(value, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Templates whose output is the FRAMEWORK'S plumbing rather than the application's own code: a developer
    /// is not expected to edit these files, so when the template changes, an app generated earlier is simply
    /// behind. <c>asdamir app doctor</c> compares exactly these files with what the current tool generates.
    /// Everything else (Program.cs, pages, the demo controller) is the app's to change and is compared by its
    /// wiring calls, not byte for byte. A name here that is not a template fails a test.
    /// </summary>
    internal static readonly HashSet<string> FrameworkOwnedTemplates = new(StringComparer.Ordinal)
    {
        "GatewayAudit", "GatewayAuditExportsController", "ServerExportObserver", "GatewayAuditTrailController", "GatewayClientSettingsController", "FreeGatewayClientSettingsController",
        "GatewayHealthController", "GatewayMenuController", "FreeGatewayMenuController", "GatewayForwardCultureHandler", "GatewayErrorTexts",
        "GatewayLocalizationController", "FreeGatewayLocalizationController", "GatewayBackgroundRunsController",
        "ServerAppUserSessionStore", "ServerAuthEndpoints", "ServerGatewayTokenAuthStateProvider",
        "ServerSessionTimeout", "ServerCultureCircuitHandler", "ServerLocalizationWarmup", "ServerThemeEndpoints",
        "RunTestsSh", "RestartSh",
        // A free-mode app's own user and role administration: the Gateway half and the two pages.
        "FreeGatewayAppAdmin", "FreeGatewayPasswordChange", "ServerUsersPage", "ServerRolesPage", "ServerAppAdminPageCss", "ServerResetPasswordPage",
        // Program.cs sends an unknown address to it: the call without the page answers an empty 404.
        "ServerNotFoundPage",
        // The second step: the Gateway half (relay / local) and the user's own "Account security" page.
        "GatewaySecurityController", "FreeGatewaySecurityController", "FreeGatewaySecondStep", "ServerMySecurityPage", "ServerMySecurityPageCss",
        // A free-mode app runs itself: its menus, settings and texts.
        "FreeGatewaySelfManagement", "ServerMenusPage", "ServerSettingsPage", "ServerTextsPage",
        // Its error log: the Gateway's sink, table and endpoints, the Server's sender, the page.
        "FreeGatewayErrorLog", "FreeServerErrorLogSender", "ServerErrorsPage",
    };

    /// <summary>Where a generated app records how it was generated (read by <c>asdamir app doctor</c>).</summary>
    internal const string ManifestPath = ".asdamir/template.json";

    /// <summary>True when the app's OWN database is Oracle — what <c>new app --db oracle</c> recorded in the manifest.</summary>
    /// <param name="appRoot">The app's root folder, or null when none was found.</param>
    internal static bool DatabaseIsOracle(string? appRoot) => ManifestSays(appRoot, "database", "oracle");

    /// <summary>
    /// True when the app at <paramref name="appRoot"/> registers with an AsdamirVault that runs on Oracle — what
    /// <c>new app --vault-provider oracle</c> recorded in the app's manifest. An app without the record (free
    /// mode, generated before Tools 2.41.0, no manifest) answers false: SQL Server, as before the option existed.
    /// </summary>
    /// <param name="appRoot">The app's root folder, or null when none was found.</param>
    internal static bool VaultIsOracle(string? appRoot) => ManifestSays(appRoot, "vaultProvider", "oracle");

    private static bool ManifestSays(string? appRoot, string property, string value)
    {
        if (appRoot is null) return false;
        var manifest = Path.Combine(appRoot, ManifestPath);
        if (!File.Exists(manifest)) return false;
        try
        {
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(manifest));
            return json.RootElement.TryGetProperty(property, out var recorded)
                && recorded.ValueKind == System.Text.Json.JsonValueKind.String
                && string.Equals(recorded.GetString(), value, StringComparison.OrdinalIgnoreCase);
        }
        catch (System.Text.Json.JsonException)
        {
            return false; // a manifest that cannot be read says nothing; doctor reports it
        }
    }

    /// <summary>This tool's own version, as <c>asdamir --version</c> prints it.</summary>
    internal static string ToolVersion =>
        (System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(
            typeof(AppCommand).Assembly)?.InformationalVersion ?? "0.0.0").Split('+')[0];

    // The framework-owned files written by the current run, relative to the app root.
    [ThreadStatic] private static List<string>? _ownedThisRun;

    private static void NoteOwned(string relPath, string templateName)
    {
        if (FrameworkOwnedTemplates.Contains(templateName)) (_ownedThisRun ??= []).Add(relPath.Replace('\\', '/'));
    }

    private sealed record RawInputs(
        string Name, DirectoryInfo Output, string NsOverride, string LocalFeed, string FrameworkVersion,
        string ServerName, string ApiName, string Database, string DbServer,
        string ConnString, string GatewayUrl, string AdminEmail, string AdminPassword, bool Yes,
        string Mode, bool Billing, bool NoSecrets, bool NoDb, string VaultProvider = "", string Db = "sqlserver");

    // Published Asdamir.* pins the generated app gets by default (restored from nuget.org).
    //
    // THERE ARE NO VERSION LITERALS HERE ANY MORE — deliberately. They are read from the ONE manifest,
    // src/Asdamir.Tools/published-versions.json, via PublishedVersions, and a test asserts this file stays
    // literal-free. Four hand-written copies of "what is published" (these constants, docs/cli.md,
    // CHANGELOG.md, and the public repo's copies) all went stale together when Core 1.7.0 / Data 1.5.0
    // shipped; one physical source makes that a single edit.
    //
    // Bump the MANIFEST at the moment of `dotnet nuget push` — never at the csproj <Version> bump. A csproj
    // version ahead of the manifest is the normal pre-publish state; a manifest ahead of nuget.org makes
    // every fresh `asdamir new app` unrestorable (NU1102/NU1109). Both directions are gated by
    // PublishedVersionsGateTests (Category=PublishedVersions).
    //
    // --framework-version overrides ALL of them with one value (used with --local-feed to build against a
    // pre-release pack).

    private static async Task<int> Run(RawInputs raw)
    {
        var interactive = !raw.Yes && !Console.IsInputRedirected;

        // Tier mode: 'commercial' (default, unchanged behaviour) vs 'free' (self-contained — emit the
        // management schema into the app's own DB). Any other value is an error.
        var isFreeMode = string.Equals(raw.Mode, "free", StringComparison.OrdinalIgnoreCase);
        if (!IsChoice("--mode", raw.Mode))
        {
            Console.Error.WriteLine("--mode must be 'free' or 'commercial'.");
            return ExitCodes.Usage;
        }

        // The product of the app's OWN database.
        var dbIsOracle = string.Equals(raw.Db, "oracle", StringComparison.OrdinalIgnoreCase);
        if (!IsChoice("--db", raw.Db))
        {
            Console.Error.WriteLine("--db must be 'sqlserver' or 'oracle'.");
            return ExitCodes.Usage;
        }

        // The product of the control plane's vault decides the dialect of what is run AGAINST that vault.
        // Not given: the same product as the app's own database (one installation, one product).
        // A free-mode app has no vault: the default says nothing there, and naming one is refused below.
        var vaultProvider = string.IsNullOrWhiteSpace(raw.VaultProvider) ? (dbIsOracle && !isFreeMode ? "oracle" : "sqlserver") : raw.VaultProvider;
        var vaultIsOracle = string.Equals(vaultProvider, "oracle", StringComparison.OrdinalIgnoreCase);
        if (!IsChoice("--vault-provider", vaultProvider))
        {
            Console.Error.WriteLine("--vault-provider must be 'sqlserver' or 'oracle'.");
            return ExitCodes.Usage;
        }
        if (vaultIsOracle && isFreeMode)
        {
            Console.Error.WriteLine("--vault-provider applies to commercial mode only: a free-mode app has no AsdamirVault. Nothing was written.");
            return ExitCodes.Usage;
        }

        // Billing is opt-in (--billing) and works in BOTH modes now:
        //   • Model A (commercial + billing): the Gateway PROXIES gateway/billing/* → AppManagement; the
        //     billing data + the Paddle secret live centrally in AsdamirVault, AppId-scoped.
        //   • Model B (free + billing): self-contained — the Gateway serves gateway/billing/* LOCALLY from
        //     the app's OWN DB via Asdamir.Payments (LocalDbBillingStore + the payment rails). No control plane.
        var hasBilling = raw.Billing;
        // Only free + billing needs the Asdamir.Payments package + the app-local store/webhook + billing
        // migrations; Model A billing is a thin proxy that needs none of that. Precomputed here so the
        // Gateway program/csproj templates can branch on a single boolean (the templater has no `&&` in
        // its model, only in conditions — but keeping the flag explicit avoids leaking Model-A billing into
        // the Gateway wiring, which must stay byte-identical to R3).
        var hasLocalBilling = hasBilling && isFreeMode;

        // THE NAME IS REQUIRED — it is the one input with no derivable default, and it is NOT covered by the
        // non-interactive fallback below.
        //
        // Measured before this check existed: `asdamir new app` with no console attached (a script, a CI
        // step, a pipeline) skipped the prompt, fell back to the placeholder "GeneratedApp", and wrote a
        // complete 67-file, 364 KB application into the current directory — exiting 0, as if that had been
        // asked for. `--yes` did the same, which is worse: it is documented as "accept every default", and a
        // placeholder is not a default. Every other prompted input genuinely derives from something (the
        // projects from the name, the database from the name, the SQL host from localhost); the name derives
        // from nothing, so there is nothing to accept on the user's behalf.
        var name = raw.Name;
        if (string.IsNullOrWhiteSpace(name) && interactive)
        {
            name = Ask(true, "Uygulama adı / App name", "GeneratedApp");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            Console.Error.WriteLine("An app name is required: asdamir new app <Name>");
            Console.Error.WriteLine(
                "It was not supplied and there is no console to prompt on (redirected input, or --yes). "
                + "Nothing was written.");
            return ExitCodes.Usage;
        }

        if (!NameArgument.IsValid(name))
        {
            Console.Error.WriteLine(NameArgument.Explain(name, "app name", "asdamir new app <Name>"));
            return ExitCodes.Usage;
        }

        var serverProject = FirstNonEmpty(raw.ServerName, () => Ask(interactive, "UI (Server) proje adı / project name", $"{name}.Server"));
        var gatewayProject = FirstNonEmpty(raw.ApiName, () => Ask(interactive, "REST API (Gateway) proje adı / project name", $"{name}.Gateway"));
        // On Oracle the database is a schema named by the connection string's user: nothing to ask for here.
        var database = dbIsOracle ? FirstNonEmpty(raw.Database, () => name)
            : FirstNonEmpty(raw.Database, () => Ask(interactive, "Veritabanı adı / Database name", name));
        var dbServer = dbIsOracle ? FirstNonEmpty(raw.DbServer, () => "localhost")
            : FirstNonEmpty(raw.DbServer, () => Ask(interactive, "SQL Server", "localhost"));

        // If a full connection string was passed via --connection-string, honor it verbatim. Otherwise gather
        // SQL-auth credentials (portable, unlike Windows Trusted_Connection) — the user + a MASKED password.
        var connString = raw.ConnString;
        var dbUser = "sa";
        var dbPassword = "";
        if (string.IsNullOrWhiteSpace(connString) && !dbIsOracle)
        {
            dbUser = interactive ? Ask(true, "SQL kullanıcı / SQL user", "sa") : "sa";
            dbPassword = interactive
                ? AskSecret("SQL şifre / SQL password (boş = user-secrets ile ayarla / empty = set via user-secrets)")
                : "";
            connString = ComposeConnString(dbServer, database, dbUser, dbPassword);
        }

        var connHasSecret = connString.Contains("password=", StringComparison.OrdinalIgnoreCase)
                            || connString.Contains("pwd=", StringComparison.OrdinalIgnoreCase);
        // A REAL secret we can write to the Gateway user-secrets: a masked password from the prompt, OR a full
        // --connection-string that carries one. (ComposeConnString uses a <your-password> PLACEHOLDER when the
        // prompt password is empty, so `connHasSecret` alone can't distinguish real from placeholder.)
        var hasRealSecret = !string.IsNullOrEmpty(dbPassword)
                         || (!string.IsNullOrWhiteSpace(raw.ConnString) && connHasSecret);
        var connIsWindowsAuth = connString.Contains("Trusted_Connection", StringComparison.OrdinalIgnoreCase)
                                || connString.Contains("Integrated Security", StringComparison.OrdinalIgnoreCase);
        // appsettings.json holds ONLY a portable, secret-free connection string. A Windows-auth
        // (Trusted_Connection) string isn't portable to Linux/macOS/containers, and a password is a
        // secret — both are left empty here and set via user-secrets / env (printed in next steps).
        var connForAppsettings = (connHasSecret || connIsWindowsAuth) ? "" : connString;
        var connNeedsSecret = string.IsNullOrEmpty(connForAppsettings);
        // Cross-platform (SQL auth) example for the user-secrets command. If a full string came via
        // --connection-string it's already in the caller's shell history, so echo it verbatim; otherwise show a
        // placeholder (User Id from the prompt) so the MASKED password is never echoed back to the terminal.
        var connSecretExample = (connHasSecret && !string.IsNullOrWhiteSpace(raw.ConnString))
            ? connString
            : dbIsOracle
                ? "User Id=<schema user>;Password=<your-password>;Data Source=//<host>:1521/<service>"
                : $"Server={dbServer},1433;Database={database};User Id={dbUser};Password=<your-password>;TrustServerCertificate=True;";

        var gatewayUrl = FirstNonEmpty(raw.GatewayUrl, () => Ask(interactive, "Gateway BaseUrl", "https://localhost:7001/"));
        if (!gatewayUrl.EndsWith('/')) gatewayUrl += "/";

        var ns = string.IsNullOrWhiteSpace(raw.NsOverride) ? name : raw.NsOverride;

        // EVERY name-like input is validated before anything is written. They all flow, verbatim, into file
        // paths (project folders), C# (namespaces), SQL (the registration + seed scripts), JSON (appsettings)
        // and shell command lines (the generated restart script, the printed next steps). Only the app name
        // used to be checked — and only its first character — so `--server-name ../../x` wrote outside the
        // output directory and `--database "x;Password=…"` rewrote the connection string.
        var inputError = ValidateInputs(serverProject, gatewayProject, database, dbServer, ns, gatewayUrl, raw.ConnString);
        if (inputError is not null)
        {
            Console.Error.WriteLine(inputError);
            Console.Error.WriteLine("Nothing was written.");
            return ExitCodes.Usage;
        }

        var appRoot = Path.Combine(raw.Output.FullName, name);
        if (Directory.Exists(appRoot) && Directory.EnumerateFileSystemEntries(appRoot).Any())
        {
            Console.Error.WriteLine($"Refusing to write into non-empty directory '{appRoot}'. Remove it first or choose a different --output.");
            return ExitCodes.RefusedExistingTarget;
        }

        // Starter admin — seeded into AsdamirVault (scoped by this app's AppId) by the generated
        // register_<app>.sql. Only the PBKDF2 hash is stored; the password is printed once below.
        var adminEmail = FirstNonEmpty(raw.AdminEmail, () => $"admin@{name.ToLowerInvariant()}.local");
        if (!IsPlausibleEmail(adminEmail))
        {
            Console.Error.WriteLine($"--admin-email '{adminEmail}' is not a usable e-mail address (one '@', no spaces or control characters, at most 256 characters). Nothing was written.");
            return ExitCodes.Usage;
        }
        var adminPassword = FirstNonEmpty(raw.AdminPassword, SeedPasswordHasher.GeneratePassword);
        var adminPasswordHash = SeedPasswordHasher.Hash(adminPassword);

        // Commercial: the app gets its OWN service key (EC P-256). The private half goes to the Gateway's
        // user-secrets (App:ServiceKeyPem) and signs the tokens the Gateway presents to AppManagement
        // (central log forwarding); the public half is written into register_<app>.sql, so AppManagement
        // verifies those tokens against THIS app's key only. With --no-secrets nothing is generated: a
        // registered public key whose private half the Gateway does not hold would stop log forwarding.
        var serviceKey = !isFreeMode && !raw.NoSecrets ? SecretsCommand.GenerateSigningKeyPair() : default;
        var hasServiceKey = serviceKey.PrivatePem is not null;

        var now = DateTime.UtcNow;
        var model = new
        {
            AppName = name,
            HasServiceKey = hasServiceKey,
            ServicePublicKeyPem = hasServiceKey ? serviceKey.PublicPem.Trim() : "",
            // SQL-escaped: every template that uses AdminEmail places it inside an N'…' literal
            // (register_<app>.sql / the free-mode management seed). An apostrophe is legal in an address
            // (o'brien@example.com) and used to terminate the literal, breaking the seed. The console output
            // below prints the RAW address.
            AdminEmail = NameArgument.SqlLiteral(adminEmail),
            AdminPasswordHash = adminPasswordHash,
            AppNameLower = name.ToLowerInvariant(),
            AppNameUpper = name.ToUpperInvariant(),
            // Short badge for the sidebar/login logo (1 letter) — the full name overflows the badge.
            AppInitial = name[..1].ToUpperInvariant(),
            ServerProject = serverProject,
            GatewayProject = gatewayProject,
            ServerTestsProject = $"{serverProject}.Tests",
            GatewayTestsProject = $"{gatewayProject}.Tests",
            Namespace = ns,
            ServerNamespace = serverProject,
            GatewayNamespace = gatewayProject,
            // Free mode → the Gateway issues JWTs + reads identity/menu/localization from its OWN DB
            // (local controllers); commercial → proxies to AppManagement. Templates branch on this.
            IsFreeMode = isFreeMode,
            // The app's own database is Oracle: the Gateway registers Asdamir.Data.Oracle's connection factory.
            IsOracle = dbIsOracle,
            DataOracleVersion = string.IsNullOrWhiteSpace(raw.FrameworkVersion) ? PublishedVersions.DataOracle : raw.FrameworkVersion,
            // Opt-in end-user billing. Templates + the conditional emit below branch on these; both false
            // leaves the app byte-identical to a non-billing scaffold.
            //   HasBilling      — any billing (Model A proxy OR Model B local): emits the Payment page.
            //   HasLocalBilling — free + billing (Model B) ONLY: the Gateway needs the Asdamir.Payments
            //                     package + AddPayments + LocalDbBillingStore. Commercial billing (Model A)
            //                     leaves the Gateway program/csproj byte-identical to R3 (it's a proxy).
            HasBilling = hasBilling,
            HasLocalBilling = hasLocalBilling,
            GeneratedAtUtc = now.ToString("u"),
            SchemaStamp = now.ToString("yyyyMMddHHmmss"),
            MigrationStamp = now.AddSeconds(1).ToString("yyyyMMddHHmmss"),
            SeedStamp = now.AddSeconds(2).ToString("yyyyMMddHHmmss"),
            // Free-mode management schema applies before the business schema (earliest stamp); its
            // stored procs apply right after the tables exist, then the management seed —
            // all still before the business schema.
            FreeModeSchemaStamp = now.AddSeconds(-8).ToString("yyyyMMddHHmmss"),
            FreeModeProcsStamp = now.AddSeconds(-7).ToString("yyyyMMddHHmmss"),
            FreeModeSeedStamp = now.AddSeconds(-6).ToString("yyyyMMddHHmmss"),
            // Single sign-on (Tools 2.37.0): after the management seed (its tables and the localization proc exist).
            FreeModeSsoStamp = now.AddSeconds(-5).ToString("yyyyMMddHHmmss"),
            // App administration (the Users and Roles pages): after the seed (the Admin role and the text procedure exist).
            FreeModeAppAdminStamp = now.AddSeconds(-4).ToString("yyyyMMddHHmmss"),
            // The second step (authenticator app, recovery codes): after app administration, before the business schema.
            FreeModeSecondStepStamp = now.AddSeconds(-3).ToString("yyyyMMddHHmmss"),
            // Access by role: after App administration (it reads Roles.IsActive).
            FreeModeAccessStamp = now.AddSeconds(-2).ToString("yyyyMMddHHmmss"),
            // The shell's texts, on their own (an app generated earlier copies this one file). Last: nothing reads them.
            FreeModeAppTextsStamp = now.AddSeconds(9).ToString("yyyyMMddHHmmss"),
            FreeModeSelfManagementStamp = now.AddSeconds(10).ToString("yyyyMMddHHmmss"),
            // Ended sessions are read from the database (Users.SessionsEndedAtUtc), not remembered by one process.
            FreeModeEndedSessionsStamp = now.AddSeconds(11).ToString("yyyyMMddHHmmss"),
            // A password somebody else chose is changed at the next sign-in; the last administrator, counted under a lock.
            FreeModePasswordStamp = now.AddSeconds(12).ToString("yyyyMMddHHmmss"),
            // The error log and its page.
            FreeModeErrorLogStamp = now.AddSeconds(13).ToString("yyyyMMddHHmmss"),
            // The proof of an existing second step, and sessions that stay ended: restates procedures of the files above.
            FreeModeProofStamp = now.AddSeconds(-1).ToString("yyyyMMddHHmmss"),
            // Free-mode (Model B) billing migrations — self-contained billing tables/procs/seed in THIS app's
            // OWN DB. Placed AFTER the business schema (+3/+4/+5): billing is independent of the demo/business
            // tables, and the free-management schema/procs it depends on (dbo.Menus/Permissions +
            // LocalizationResource_UpsertValue) are already applied. Schema → procs → seed order.
            FreeModeBillingSchemaStamp = now.AddSeconds(3).ToString("yyyyMMddHHmmss"),
            FreeModeBillingProcsStamp = now.AddSeconds(4).ToString("yyyyMMddHHmmss"),
            FreeModeBillingSeedStamp = now.AddSeconds(5).ToString("yyyyMMddHHmmss"),
            // Background-run store (dbo.BackgroundRuns + guarded state-transition procs) — the app's OWN
            // operational state, emitted in BOTH modes. Applied last (+6s): the table is standalone (no FK),
            // so ordering only needs to be unique, and last keeps it out of the way of every other migration.
            BackgroundRunsStamp = now.AddSeconds(6).ToString("yyyyMMddHHmmss"),
            // Separation of duties: after everything that seeds a role or a permission, before the app's own
            // migrations (one of which declares its rules).
            FreeModeSeparationStamp = now.AddSeconds(7).ToString("yyyyMMddHHmmss"),
            // Nobody gives more than they hold: beside the separation rules, whose lock it shares.
            FreeModeAuthorityStamp = now.AddSeconds(8).ToString("yyyyMMddHHmmss"),
            LocalFeedPath = string.IsNullOrWhiteSpace(raw.LocalFeed) ? "" : raw.LocalFeed.Replace('\\', '/'),
            HasLocalFeed = !string.IsNullOrWhiteSpace(raw.LocalFeed),
            // Asdamir.* pins. --framework-version overrides all four with one value (smoke uses this to pin the
            // locally-packed pre-release); otherwise each defaults to its published baseline.
            CoreVersion = string.IsNullOrWhiteSpace(raw.FrameworkVersion) ? PublishedVersions.Core : raw.FrameworkVersion,
            DataVersion = string.IsNullOrWhiteSpace(raw.FrameworkVersion) ? PublishedVersions.Data : raw.FrameworkVersion,
            WebVersion = string.IsNullOrWhiteSpace(raw.FrameworkVersion) ? PublishedVersions.Web : raw.FrameworkVersion,
            PaymentsVersion = string.IsNullOrWhiteSpace(raw.FrameworkVersion) ? PublishedVersions.Payments : raw.FrameworkVersion,
            DatabaseName = database,
            ConnectionStringForAppsettings = connForAppsettings,
            GatewayBaseUrl = gatewayUrl,
            // launchSettings.json applicationUrl values — fixed ports so `dotnet run` never falls back to
            // the ASP.NET default :5000 (which collides with macOS AirPlay Receiver). The Gateway port
            // MUST equal Gateway:BaseUrl (the Server calls it there); the slash is trimmed for Kestrel.
            GatewayUrlNoSlash = gatewayUrl.TrimEnd('/'),
            ServerUrl = "https://localhost:7010",
        };

        // (relative target path, template resource name)
        var outputs = new[]
        {
            // Root
            ($"{name}.sln",                                               "Solution"),
            ("Directory.Packages.props",                                  "DirectoryPackages"),
            ("Directory.Build.props",                                     "DirectoryBuild"),
            ("nuget.config",                                              "NugetConfig"),
            // Clean test output: `./run-tests.sh` runs the suite and prints one PASS/FAIL line per test
            // (parses the TRX), with zero build/host/xUnit noise. See the script header.
            ("run-tests.sh",                                              "RunTestsSh"),
            // Per-app stop+start of both tiers (Gateway + Server). Restart after a config/secret/migration
            // /localization-seed change — a running host caches DB-backed localization + config at startup.
            ($"restart-{model.AppNameLower}.sh",                          "RestartSh"),
            (".gitignore",                                                "GitIgnore"),
            // Free apps get a self-contained README (no control plane); commercial gets the proxy one.
            ("README.md",                                                 isFreeMode ? "FreeAppReadme" : "AppReadme"),
            // The project's rules for Claude Code and for developers (the app's own file from here on), and
            // the folder each session's notes go to. An app without them relearns the same rules by mistake.
            ("CLAUDE.md",                                                 "AppClaudeMd"),
            (".claude/memory/README.md",                                  "AppMemoryReadme"),

            // Server (consumes framework UI/auth/localization via DI)
            ($"src/{serverProject}/{serverProject}.csproj",               "ServerCsproj"),
            ($"src/{serverProject}/Program.cs",                           "ServerProgram"),
            // Re-applies the picked culture on the interactive circuit so L["..."] localizes on
            // @rendermode InteractiveServer pages too (SSR-only UseRequestLocalization isn't enough).
            ($"src/{serverProject}/CultureCircuitHandler.cs",             "ServerCultureCircuitHandler"),
            ($"src/{serverProject}/Components/App.razor",                 "ServerAppRazor"),
            ($"src/{serverProject}/Components/Routes.razor",              "ServerRoutesRazor"),
            ($"src/{serverProject}/Components/_Imports.razor",            "ServerImportsRazor"),
            ($"src/{serverProject}/Components/Layout/MainLayout.razor",   "ServerMainLayout"),
            ($"src/{serverProject}/Components/Layout/MainLayout.razor.css", "ServerMainLayoutCss"),
            ($"src/{serverProject}/Components/Layout/AppTheme.razor",     "ServerAppTheme"),
            ($"src/{serverProject}/Components/Layout/DarkModeToggle.razor", "ServerDarkModeToggle"),
            ($"src/{serverProject}/Components/Layout/DarkModeToggle.razor.css", "ServerDarkModeToggleCss"),
            ($"src/{serverProject}/Components/Layout/ThemeSelector.razor", "ServerThemeSelector"),
            ($"src/{serverProject}/Components/Layout/ThemeSelector.razor.css", "ServerThemeSelectorCss"),
            ($"src/{serverProject}/Components/Layout/LanguageSelector.razor", "ServerLanguageSelector"),
            ($"src/{serverProject}/Components/Layout/LanguageSelector.razor.css", "ServerLanguageSelectorCss"),
            ($"src/{serverProject}/Components/Layout/EmptyLayout.razor",  "ServerEmptyLayout"),
            ($"src/{serverProject}/Components/Layout/EmptyLayout.razor.css", "ServerEmptyLayoutCss"),
            ($"src/{serverProject}/Components/Layout/SessionTimeout.razor","ServerSessionTimeout"),
            ($"src/{serverProject}/Components/Layout/NavMenu.razor",      "ServerNavMenu"),
            ($"src/{serverProject}/Components/Pages/Home.razor",          "ServerHomePage"),
            ($"src/{serverProject}/Components/Pages/Home.razor.css",      "ServerHomePageCss"),
            ($"src/{serverProject}/Components/Pages/Login.razor",         "ServerLoginPage"),
            ($"src/{serverProject}/Components/Pages/Login.razor.css",     "ServerLoginPageCss"),
            ($"src/{serverProject}/Components/Pages/NotFound.razor",      "ServerNotFoundPage"),
            // Self-service change-password (profile menu → /change-password), BOTH modes: free posts to
            // the Gateway's LOCAL endpoint; commercial to the Gateway proxy → AppManagement's
            // app-change-password. A free app also takes here whoever signs in with a password an administrator chose.
            ($"src/{serverProject}/Components/Pages/ChangePassword.razor",     "ServerChangePasswordPage"),
            ($"src/{serverProject}/Components/Pages/ChangePassword.razor.css", "ServerChangePasswordPageCss"),
            ($"src/{serverProject}/Components/Pages/MySecurity.razor",         "ServerMySecurityPage"),
            ($"src/{serverProject}/Components/Pages/MySecurity.razor.css",     "ServerMySecurityPageCss"),
            ($"src/{serverProject}/Components/Pages/AccessDenied.razor",  "ServerAccessDeniedPage"),
            ($"src/{serverProject}/Auth/AuthEndpoints.cs",                "ServerAuthEndpoints"),
            ($"src/{serverProject}/Auth/AppUserSessionStore.cs",          "ServerAppUserSessionStore"),
            // Keeps the `access_token` claim CURRENT (renews it via gateway/auth/refresh) — pages read it for
            // every Gateway call. Registered in ServerProgram as the app's AuthenticationStateProvider.
            ($"src/{serverProject}/Auth/GatewayTokenAuthenticationStateProvider.cs", "ServerGatewayTokenAuthStateProvider"),
            ($"src/{serverProject}/Auth/ThemeEndpoints.cs",               "ServerThemeEndpoints"),
            ($"src/{serverProject}/Services/LocalizationWarmupService.cs", "ServerLocalizationWarmup"),
            ($"src/{serverProject}/appsettings.json",                     "ServerAppsettings"),
            ($"src/{serverProject}/Properties/launchSettings.json",       "ServerLaunchSettings"),
            ($"src/{serverProject}/wwwroot/app.css",                      "ServerAppCss"),

            // Gateway (framework error handling + JWT validation + health)
            ($"src/{gatewayProject}/{gatewayProject}.csproj",             "GatewayCsproj"),
            ($"src/{gatewayProject}/Program.cs",                          "GatewayProgram"),
            ($"src/{gatewayProject}/Controllers/HealthController.cs",     "GatewayHealthController"),
            // Free mode → local controllers that read the app's OWN DB + issue JWTs; commercial → proxies
            // to AppManagement. Same target filenames, different templates.
            ($"src/{gatewayProject}/Controllers/AuthController.cs",       isFreeMode ? "FreeGatewayAuthController" : "GatewayAuthController"),
            // The signed-in person's own second step ("Account security"): central in commercial mode, local in free mode.
            ($"src/{gatewayProject}/Controllers/SecurityController.cs",   isFreeMode ? "FreeGatewaySecurityController" : "GatewaySecurityController"),
            ($"src/{gatewayProject}/Controllers/MenuController.cs",       isFreeMode ? "FreeGatewayMenuController" : "GatewayMenuController"),
            ($"src/{gatewayProject}/Controllers/LocalizationController.cs", isFreeMode ? "FreeGatewayLocalizationController" : "GatewayLocalizationController"),
            ($"src/{gatewayProject}/Controllers/DemoItemsController.cs",   "GatewayDemoItemsController"),
            // Background-run status (poll) endpoint — GET /background-runs/{id}, BOTH modes. Fail-closed
            // [Authorize] + tenant-scoped via IBackgroundRunService; the enqueue/trigger is job-specific and
            // left to the app. Pairs with the AddBackgroundRuns wiring in Program.cs.
            ($"src/{gatewayProject}/Controllers/BackgroundRunsController.cs", "GatewayBackgroundRunsController"),
            // Audit trail: a global filter records every state-changing request. A commercial app delivers the
            // entries to AppManagement's central trail (no local table, no read endpoint); a free-mode app
            // keeps them in its own dbo.AuditLog and serves them at gateway/admin/audittrail (added below).
            ($"src/{gatewayProject}/Audit/Audit.cs",                     "GatewayAudit"),
            // Exports are part of the trail: the Server reports each one (ExportObserver) to this endpoint.
            ($"src/{gatewayProject}/Controllers/AuditExportsController.cs", "GatewayAuditExportsController"),
            ($"src/{serverProject}/Auth/ExportObserver.cs",                "ServerExportObserver"),
            ($"src/{gatewayProject}/appsettings.json",                   "GatewayAppsettings"),
            ($"src/{gatewayProject}/Properties/launchSettings.json",     "GatewayLaunchSettings"),

            // Tests
            ($"tests/{serverProject}.Tests/{serverProject}.Tests.csproj", "ServerTestsCsproj"),
            ($"tests/{serverProject}.Tests/HomePageRenderTests.cs",       "ServerTestsHome"),
            ($"tests/{serverProject}.Tests/Usings.cs",                    "ServerTestsUsings"),
            ($"tests/{serverProject}.Tests/ReadinessTests.cs",            "ServerTestsReadiness"),
            ($"tests/{serverProject}.Tests/ExportObserverTests.cs",       "ServerTestsExportObserver"),
            ($"tests/{gatewayProject}.Tests/{gatewayProject}.Tests.csproj","GatewayTestsCsproj"),
            ($"tests/{gatewayProject}.Tests/SmokeFactory.cs",             "GatewayTestsSmokeFactory"),
            ($"tests/{gatewayProject}.Tests/HealthEndpointTests.cs",      "GatewayTestsHealth"),
            ($"tests/{gatewayProject}.Tests/AuditTrailTests.cs",          "GatewayTestsAudit"),
            ($"tests/{gatewayProject}.Tests/SignInRateLimitTests.cs",     "GatewayTestsSignInLimit"),
            ($"tests/{gatewayProject}.Tests/TrustedProxyTests.cs",        "GatewayTestsTrustedProxy"),
            ($"tests/{gatewayProject}.Tests/ApiSecurityHeadersTests.cs",  "GatewayTestsSecurityHeaders"),
            ($"tests/{gatewayProject}.Tests/AuthorizationMatrixTests.cs", "GatewayTestsAuthorizationMatrix"),
            ($"tests/{gatewayProject}.Tests/Usings.cs",                   "GatewayTestsUsings"),

            // NOTE: the AppManagement onboarding script (register_<app>.sql) is emitted below, COMMERCIAL
            // ONLY — a free app is self-contained and has no control plane to register against.
        };

        // Migrations: a rendered placeholder that only prints a note (schema / seed are static assets below).
        // It is T-SQL and does nothing, so an app whose own database is Oracle does not get it.
        if (!dbIsOracle)
            outputs = [.. outputs, ($"db/migrations/V{model.MigrationStamp}__bootstrap.sql", "AppMigrationBootstrap")];

        // Free mode with billing: the Gateway itself decides where a payer may be sent back to.
        if (hasLocalBilling)
            outputs = [.. outputs, ($"tests/{gatewayProject}.Tests/BillingReturnAddressTests.cs", "GatewayTestsBillingReturnAddress")];

        // Free mode keeps its audit trail locally, so it also gets the endpoint that reads it.
        if (isFreeMode)
            outputs = [.. outputs, ($"src/{gatewayProject}/Controllers/AuditTrailController.cs", "GatewayAuditTrailController")];
        // Commercial: client settings (session timeout) are central, so the Gateway relays AppManagement's
        // answer for this app. (Free mode serves its own — FreeGatewayClientSettingsController, written below.)
        // The generated Server has always called gateway/client-settings; until Tools 2.5.1 a commercial
        // Gateway had no such route, the call was refused, and an operator's setting never took effect.
        else
            outputs = [.. outputs, ($"src/{gatewayProject}/Controllers/ClientSettingsController.cs", "GatewayClientSettingsController")];

        _ownedThisRun = [];
        var written = 0;
        foreach (var (relPath, templateName) in outputs)
        {
            var target = Path.Combine(appRoot, relPath);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target)) { Console.WriteLine($"  SKIP (exists): {relPath}"); continue; }
            File.WriteAllText(target, TemplateRenderer.Render(templateName, model));
            NoteOwned(relPath, templateName);
            // Shell scripts (run-tests.sh) need the executable bit so `./run-tests.sh` works out of the box.
            if (!OperatingSystem.IsWindows() && relPath.EndsWith(".sh", StringComparison.Ordinal))
                File.SetUnixFileMode(target, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            Console.WriteLine($"  WROTE: {relPath}");
            written++;
        }

        // Free-mode ONLY: the management schema (identity / RBAC / menu / localization / config) into
        // THIS app's OWN database — single-tenant, no AppId. Commercial mode omits it (that data lives
        // centrally in AsdamirVault, managed from AppManagement).
        if (isFreeMode)
        {
            if (dbIsOracle)
            {
                // The Oracle forms. Schema and procedures are written for Oracle; the seeds' ROWS (permissions,
                // settings, texts) are read out of the SQL Server seeds, so both databases are seeded from one list.
                written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeSchemaStamp}__freemode_management_schema.sql", "FreeModeManagementSchemaOracle.sql");
                written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeProcsStamp}__freemode_management_procs.sql", "FreeModeManagementProcsOracle.sql");
                var seedRows = OracleSeed.Rows(TemplateRenderer.Render("FreeModeManagementSeed", model));
                written += WriteRendered(appRoot, $"db/migrations/V{model.FreeModeSeedStamp}__freemode_management_seed.sql", "FreeModeManagementSeedOracle", new
                {
                    model.AppName, model.AdminEmail, model.AdminPasswordHash,
                    PermissionCalls = OracleSeed.Calls("perm", seedRows.Where(r => r.Length == 2)),
                    SettingCalls = OracleSeed.Calls("setting", seedRows.Where(r => r.Length == 4)),
                    TextBlocks = OracleSeed.TextBlocks(OracleSeed.Texts(seedRows)),
                });
                var adminRows = OracleSeed.Rows(TemplateRenderer.ReadAsset("FreeModeAppAdministration.sql"));
                written += WriteRendered(appRoot, $"db/migrations/V{model.FreeModeAppAdminStamp}__freemode_app_administration.sql", "FreeModeAppAdministrationOracle", new
                {
                    TextBlocks = OracleSeed.TextBlocks(OracleSeed.Texts(adminRows)),
                });
                var ssoRows = OracleSeed.Rows(TemplateRenderer.ReadAsset("FreeModeSingleSignOn.sql"));
                written += WriteRendered(appRoot, $"db/migrations/V{model.FreeModeSsoStamp}__freemode_single_sign_on.sql", "FreeModeSingleSignOnOracle", new
                {
                    SettingCalls = OracleSeed.Calls("setting", ssoRows.Where(r => r.Length == 4)),
                    TextBlocks = OracleSeed.TextBlocks(OracleSeed.Texts(ssoRows)),
                });
                var secondStepRows = OracleSeed.Rows(TemplateRenderer.ReadAsset("FreeModeSecondStep.sql"));
                written += WriteRendered(appRoot, $"db/migrations/V{model.FreeModeSecondStepStamp}__freemode_second_step.sql", "FreeModeSecondStepOracle", new
                {
                    SettingCalls = OracleSeed.Calls("setting", secondStepRows.Where(r => r.Length == 4)),
                    TextBlocks = OracleSeed.TextBlocks(OracleSeed.Texts(secondStepRows)),
                });
                written += WriteRendered(appRoot, $"db/migrations/V{model.FreeModeAccessStamp}__freemode_access_by_role.sql", "FreeModeAccessByRoleOracle", new
                {
                    TextBlocks = OracleSeed.TextBlocks(OracleSeed.Texts(OracleSeed.Rows(TemplateRenderer.ReadAsset("FreeModeAccessByRole.sql")))),
                });
                written += WriteRendered(appRoot, $"db/migrations/V{model.FreeModeProofStamp}__freemode_second_step_proof.sql", "FreeModeSecondStepProofOracle", new
                {
                    TextBlocks = OracleSeed.TextBlocks(OracleSeed.Texts(OracleSeed.Rows(TemplateRenderer.ReadAsset("FreeModeSecondStepProof.sql")))),
                });
                written += WriteRendered(appRoot, $"db/migrations/V{model.FreeModeAppTextsStamp}__freemode_app_texts.sql", "FreeModeAppTextsOracle", new
                {
                    TextBlocks = OracleSeed.TextBlocks(OracleSeed.Texts(OracleSeed.Rows(TemplateRenderer.ReadAsset("FreeModeAppTexts.sql"))), onlyMissing: true),
                });
                written += WriteRendered(appRoot, $"db/migrations/V{model.FreeModeSeparationStamp}__freemode_separation_of_duties.sql", "FreeModeSeparationOfDutiesOracle", new
                {
                    TextBlocks = OracleSeed.TextBlocks(OracleSeed.Texts(OracleSeed.Rows(TemplateRenderer.ReadAsset("FreeModeSeparationOfDuties.sql")))),
                });
                written += WriteRendered(appRoot, $"db/migrations/V{model.FreeModeAuthorityStamp}__freemode_authority.sql", "FreeModeAuthorityOracle", new
                {
                    TextBlocks = OracleSeed.TextBlocks(OracleSeed.Texts(OracleSeed.Rows(TemplateRenderer.ReadAsset("FreeModeAuthority.sql")))),
                });
                var selfRows = OracleSeed.Rows(TemplateRenderer.ReadAsset("FreeModeSelfManagement.sql"));
                written += WriteRendered(appRoot, $"db/migrations/V{model.FreeModeSelfManagementStamp}__freemode_self_management.sql", "FreeModeSelfManagementOracle", new
                {
                    PermissionCalls = OracleSeed.Calls("perm", selfRows.Where(r => r.Length == 2)),
                    TextBlocks = OracleSeed.TextBlocks(OracleSeed.Texts(selfRows), onlyMissing: true),
                });
                written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeEndedSessionsStamp}__freemode_ended_sessions.sql", "FreeModeEndedSessionsOracle.sql");
                written += WriteRendered(appRoot, $"db/migrations/V{model.FreeModePasswordStamp}__freemode_password_and_administrators.sql", "FreeModePasswordAndAdministratorsOracle", new
                {
                    TextBlocks = OracleSeed.TextBlocks(OracleSeed.Texts(OracleSeed.Rows(TemplateRenderer.ReadAsset("FreeModePasswordAndAdministrators.sql"))), onlyMissing: true),
                });
                var errorLogRows = OracleSeed.Rows(TemplateRenderer.ReadAsset("FreeModeErrorLog.sql"));
                written += WriteRendered(appRoot, $"db/migrations/V{model.FreeModeErrorLogStamp}__freemode_error_log.sql", "FreeModeErrorLogOracle", new
                {
                    PermissionCalls = OracleSeed.Calls("perm", errorLogRows.Where(r => r.Length == 2)),
                    SettingCalls = OracleSeed.Calls("setting", errorLogRows.Where(r => r.Length == 4)),
                    TextBlocks = OracleSeed.TextBlocks(OracleSeed.Texts(errorLogRows), onlyMissing: true),
                });
            }
            else
            {
            written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeSchemaStamp}__freemode_management_schema.sql", "FreeModeManagementSchema.sql");
            // Companion procs (login / RBAC / menu / localization / config) — AppId-free, single-tenant.
            written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeProcsStamp}__freemode_management_procs.sql", "FreeModeManagementProcs.sql");
            // Management seed (admin user + Admin role + grants + Dashboard menu + config + localization)
            // into THIS app's OWN DB — rendered (placeholders), so it goes through Render, not WriteAsset.
            written += WriteRendered(appRoot, $"db/migrations/V{model.FreeModeSeedStamp}__freemode_management_seed.sql", "FreeModeManagementSeed", model);
            // Single sign-on: the link table, its procedures, the Authentication:* settings and the sign-in texts.
            written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeSsoStamp}__freemode_single_sign_on.sql", "FreeModeSingleSignOn.sql");
            // App administration: Roles.IsActive, the AppAdmin_* procedures, users.manage / roles.manage, the two menus, texts.
            written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeAppAdminStamp}__freemode_app_administration.sql", "FreeModeAppAdministration.sql");
            // The second step: enrolments, recovery codes, their procedures, the TwoFactor:* settings and the texts.
            written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeSecondStepStamp}__freemode_second_step.sql", "FreeModeSecondStep.sql");
            // Access by role: a user with no active role does not sign in (User_HasActiveRole), and its texts.
            written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeAccessStamp}__freemode_access_by_role.sql", "FreeModeAccessByRole.sql");
            // An existing second step is proved before another is set up; one decision per attempt; sessions that stay ended.
            written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeProofStamp}__freemode_second_step_proof.sql", "FreeModeSecondStepProof.sql");
            // The shell's texts, on their own: an app generated earlier copies this file and no other seed.
            written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeAppTextsStamp}__freemode_app_texts.sql", "FreeModeAppTexts.sql");
            // Separation of duties: the rules' tables, the triggers that decide, and the texts.
            written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeSeparationStamp}__freemode_separation_of_duties.sql", "FreeModeSeparationOfDuties.sql");
            // Nobody gives more than they hold, nobody acts on somebody who holds more.
            written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeAuthorityStamp}__freemode_authority.sql", "FreeModeAuthority.sql");
            // The app runs itself: the Menus, Settings and Texts pages' procedures, permissions, menu entries and texts.
            written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeSelfManagementStamp}__freemode_self_management.sql", "FreeModeSelfManagement.sql");
            // Which sessions were ended, for a Gateway that has just started (or another instance of it).
            written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeEndedSessionsStamp}__freemode_ended_sessions.sql", "FreeModeEndedSessions.sql");
            // Who must choose their own password, and the last administrator when two changes run at once.
            written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModePasswordStamp}__freemode_password_and_administrators.sql", "FreeModePasswordAndAdministrators.sql");
            written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeErrorLogStamp}__freemode_error_log.sql", "FreeModeErrorLog.sql");
            }
            // The Gateway half of the Users and Roles pages, over this app's own tables.
            written += WriteRendered(appRoot, $"src/{gatewayProject}/Auth/AppAdministration.cs", "FreeGatewayAppAdmin", model);
            written += WriteRendered(appRoot, $"src/{gatewayProject}/Auth/PasswordChange.cs", "FreeGatewayPasswordChange", model);
            written += WriteRendered(appRoot, $"tests/{gatewayProject}.Tests/AppAdministrationTests.cs", "GatewayTestsFreeAppAdmin", model);
            // The Users and Roles pages exist in a free app only: its own administrator manages its people here. A
            // commercial app is managed from AppManagement and has neither the pages nor their permissions.
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/Users.razor", "ServerUsersPage", model);
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/Users.razor.css", "ServerAppAdminPageCss", model);
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/Roles.razor", "ServerRolesPage", model);
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/Roles.razor.css", "ServerAppAdminPageCss", model);
            // The app's own menus, settings and texts: the Gateway half and the three pages. There is no control plane to do it.
            written += WriteRendered(appRoot, $"src/{gatewayProject}/Auth/AppSelfManagement.cs", "FreeGatewaySelfManagement", model);
            written += WriteRendered(appRoot, $"tests/{gatewayProject}.Tests/AppSelfManagementTests.cs", "GatewayTestsFreeSelfManagement", model);
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/Menus.razor", "ServerMenusPage", model);
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/Settings.razor", "ServerSettingsPage", model);
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/Settings.razor.css", "ServerAppAdminPageCss", model);
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/Texts.razor", "ServerTextsPage", model);
            // What went wrong: the Gateway writes its own and the Server's warnings and errors, the page reads them.
            written += WriteRendered(appRoot, $"src/{gatewayProject}/Logging/ErrorLog.cs", "FreeGatewayErrorLog", model);
            written += WriteRendered(appRoot, $"src/{serverProject}/Services/ErrorLogSender.cs", "FreeServerErrorLogSender", model);
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/Errors.razor", "ServerErrorsPage", model);
            written += WriteRendered(appRoot, $"tests/{gatewayProject}.Tests/ErrorLogTests.cs", "GatewayTestsFreeErrorLog", model);
            written += WriteRendered(appRoot, $"tests/{serverProject}.Tests/ErrorLogSenderTests.cs", "ServerTestsErrorLog", model);
            // Local identity data access (login/RBAC procs) — auto-registered by the Gateway's
            // DI-by-convention scan (IFreeIdentityRepository -> FreeIdentityRepository).
            written += WriteRendered(appRoot, $"src/{gatewayProject}/Auth/FreeIdentityRepository.cs", "FreeGatewayIdentityRepository", model);
            // Where a two-factor code leaves the app. The database holds only a digest of it, so this is the
            // app's one place to deliver it; the generated default delivers nothing and refuses the sign-in.
            written += WriteRendered(appRoot, $"src/{gatewayProject}/Auth/TwoFactorCodeSender.cs", "FreeGatewayTwoFactorCodeSender", model);
            // The second step's rows and rules (authenticator app, recovery codes, who must and what counts).
            written += WriteRendered(appRoot, $"src/{gatewayProject}/Auth/SecondStep.cs", "FreeGatewaySecondStep", model);
            written += WriteRendered(appRoot, $"tests/{gatewayProject}.Tests/TwoFactorSignInTests.cs", "GatewayTestsTwoFactor", model);
            written += WriteRendered(appRoot, $"tests/{gatewayProject}.Tests/SecondStepTests.cs", "GatewayTestsSecondStep", model);
            // The app's password policy (Password:* rows) on change-password — the test that drives it.
            written += WriteRendered(appRoot, $"tests/{gatewayProject}.Tests/PasswordPolicyTests.cs", "GatewayTestsPasswordPolicy", model);
            // Local menu / localization / config reads (auto-registered) + the client-settings controller
            // that the commercial Gateway never served (a gap) — all reading the app's OWN DB.
            written += WriteRendered(appRoot, $"src/{gatewayProject}/Auth/FreeManagementRepository.cs", "FreeGatewayManagementRepository", model);
            // ILocalizationService over the app's OWN DB — GlobalExceptionHandling needs it to LOCALIZE error
            // messages (error.<code>); without it every error falls back to the generic English string.
            written += WriteRendered(appRoot, $"src/{gatewayProject}/Auth/FreeLocalizationService.cs", "FreeGatewayLocalizationService", model);
            written += WriteRendered(appRoot, $"src/{gatewayProject}/Controllers/ClientSettingsController.cs", "FreeGatewayClientSettingsController", model);
            // The reader of the app's own audit trail: a page in the Server (the Gateway half is in
            // AuditTrailController.cs) and the test that pins permission + reason.
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/AuditTrail.razor", "ServerAuditTrailPage", model);
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/AuditTrail.razor.css", "ServerAuditTrailPageCss", model);
            written += WriteRendered(appRoot, $"tests/{gatewayProject}.Tests/AuditTrailViewTests.cs", "GatewayTestsAuditView", model);
        }
        else
        {
            // Commercial ONLY: the AppManagement onboarding script (run against the AsdamirVault DB, not
            // this app's) — registers the app + seeds its central AppId-scoped management data. A free app
            // has no control plane, so this is not emitted there.
            written += WriteRendered(appRoot, $"db/admin-onboarding/register_{model.AppNameLower}.sql", vaultIsOracle ? "AppAdminOnboardingOracle" : "AppAdminOnboarding", model);
            // "Forgot password" exists where a reset mail can be sent: the control plane sends it. A free-mode
            // app has no mail transport, so it gets neither the page nor the link on its sign-in page.
            // App:PublicUrl (applied to the vault after the registration script). The app has no Users and Roles pages:
            // a commercial app's people are managed in AppManagement, by the platform's administrator.
            written += WriteRendered(appRoot, "db/admin-onboarding/seed_app_address.sql", vaultIsOracle ? "AppAddressSeedOracle" : "AppAddressSeed", model);
            // Texts only. The Oracle form's calls are the rows of the SQL Server form: one list for both products.
            written += WriteRendered(appRoot, "db/admin-onboarding/seed_app_texts.sql", vaultIsOracle ? "AppTextsSeedOracle" : "AppTextsSeed", new
            {
                model.AppName, model.AppNameLower,
                TextCalls = vaultIsOracle ? OracleSeed.Calls("text", OracleSeed.Texts(OracleSeed.Rows(TemplateRenderer.Render("AppTextsSeed", model)))) : "",
            });
            // The second step: the app's two settings and its pages' texts. The texts are the rows of the free-mode
            // migration (one list for both modes and both products); a refusal's sentence is AppManagement's own.
            var secondStepTexts = OracleSeed.Texts(OracleSeed.Rows(TemplateRenderer.ReadAsset("FreeModeSecondStep.sql"))
                    .Concat(OracleSeed.Rows(TemplateRenderer.ReadAsset("FreeModeSecondStepProof.sql"))))
                .Where(r => !r[0].StartsWith("error.", StringComparison.Ordinal) && !r[0].StartsWith("AppAdmin.", StringComparison.Ordinal)).ToList();
            written += WriteRendered(appRoot, "db/admin-onboarding/seed_second_step.sql", vaultIsOracle ? "SecondStepSeedOracle" : "SecondStepSeed", new
            {
                model.AppName, model.AppNameLower,
                TextRows = OracleSeed.TsqlRows(secondStepTexts),
                TextCalls = OracleSeed.Calls("text", secondStepTexts),
            });
            written += WriteRendered(appRoot, $"tests/{gatewayProject}.Tests/CentralAccountsTests.cs", "GatewayTestsCentralAccounts", model);
            // The page the password-reset mail links to (the mail names THIS app and opens THIS app).
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/ResetPassword.razor", "ServerResetPasswordPage", model);
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/ResetPassword.razor.css", "ServerResetPasswordPageCss", model);
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/ForgotPassword.razor", "ServerForgotPasswordPage", model);
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/ForgotPassword.razor.css", "ServerForgotPasswordPageCss", model);
            // Passes the caller's language on to AppManagement (sign-in, password change, billing refusals).
            written += WriteRendered(appRoot, $"src/{gatewayProject}/Http/ForwardCultureHandler.cs", "GatewayForwardCultureHandler", model);
            written += WriteRendered(appRoot, $"src/{gatewayProject}/Http/CentralErrorTexts.cs", "GatewayErrorTexts", model);
            written += WriteRendered(appRoot, $"tests/{gatewayProject}.Tests/CultureForwardingTests.cs", "GatewayTestsCultureForwarding", model);
            written += WriteRendered(appRoot, $"tests/{gatewayProject}.Tests/ErrorTextsTests.cs", "GatewayTestsErrorTexts", model);
            // A session ended in AppManagement is refused by this app's Gateway (commercial only: a free app
            // has no control plane that could end one).
            written += WriteRendered(appRoot, $"tests/{gatewayProject}.Tests/SessionCutoffTests.cs", "GatewayTestsSessionCutoffs", model);
            // A test host reaches no real AppManagement, and two test hosts keep their own logs.
            written += WriteRendered(appRoot, $"tests/{gatewayProject}.Tests/AppManagementIsolationTests.cs", "GatewayTestsAppManagementIsolation", model);
        }

        // Opt-in billing (--billing). Emitted ONLY when --billing is passed; without it not a single billing
        // file is written, so a non-billing scaffold is byte-identical to before this feature.
        if (hasBilling)
        {
            // Shared BOTH modes — the end-user Payment page (+ scoped CSS). Its gateway/billing/* calls are
            // served by the local Gateway in free mode and proxied to AppManagement in commercial mode; the
            // page (and its template) is identical either way.
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/Payment.razor", "ServerPaymentPage", model);
            written += WriteRendered(appRoot, $"src/{serverProject}/Components/Pages/Payment.razor.css", "ServerPaymentPageCss", model);

            if (isFreeMode)
            {
                // Model B (free + billing): self-contained LOCAL billing REST at the SAME gateway/billing/*
                // routes the page calls, backed by Asdamir.Payments (LocalDbBillingStore + IPaymentService) over
                // THIS app's OWN DB — no proxy, no AppManagement. Plus the app-local webhook sink, and the
                // single-tenant billing tables + operational procs + permission/menu/localization seed as
                // journaled migrations (so `db apply` sets it all up).
                written += WriteRendered(appRoot, $"src/{gatewayProject}/Controllers/BillingController.cs", "FreeGatewayBillingController", model);
                written += WriteRendered(appRoot, $"src/{gatewayProject}/Controllers/BillingWebhookController.cs", "FreeGatewayBillingWebhookController", model);
                if (dbIsOracle)
                {
                    // The Oracle forms; the seed's texts are the rows of the SQL Server seed (OracleSeed).
                    written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeBillingSchemaStamp}__freemode_billing_schema.sql", "FreeModeBillingSchemaOracle.sql");
                    written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeBillingProcsStamp}__freemode_billing_procs.sql", "FreeModeBillingProcsOracle.sql");
                    written += WriteRendered(appRoot, $"db/migrations/V{model.FreeModeBillingSeedStamp}__freemode_billing_seed.sql", "FreeModeBillingSeedOracle", new
                    {
                        TextBlocks = OracleSeed.TextBlocks(OracleSeed.Texts(OracleSeed.Rows(TemplateRenderer.ReadAsset("FreeModeBillingSeed.sql")))),
                    });
                }
                else
                {
                written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeBillingSchemaStamp}__freemode_billing_schema.sql", "FreeModeBillingSchema.sql");
                written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeBillingProcsStamp}__freemode_billing_procs.sql", "FreeModeBillingProcs.sql");
                written += WriteAsset(appRoot, $"db/migrations/V{model.FreeModeBillingSeedStamp}__freemode_billing_seed.sql", "FreeModeBillingSeed.sql");
                }
            }
            else
            {
                // Model A (commercial + billing): the Gateway PROXIES gateway/billing/* → AppManagement (no DB,
                // no Paddle secret here); the seed adds the billing menu/permission + localization + Paddle
                // config templates into AsdamirVault (AppId-scoped). BYTE-IDENTICAL to the R3 output.
                written += WriteRendered(appRoot, $"src/{gatewayProject}/Controllers/BillingController.cs", "GatewayBillingController", model);
                written += WriteRendered(appRoot, $"db/admin-onboarding/seed_billing.sql", vaultIsOracle ? "BillingSeedOracle" : "BillingSeed", model);
            }
        }

        // Demo-only schema + seed (this app's OWN business DB — no management tables/data).
        written += WriteAsset(appRoot, $"db/migrations/V{model.SchemaStamp}__schema.sql", dbIsOracle ? "DbSchemaOracle.sql" : "DbSchema.sql");
        written += WriteAsset(appRoot, $"db/migrations/V{model.SeedStamp}__seed.sql", dbIsOracle ? "DbSeedOracle.sql" : "DbSeed.sql");

        // Background-run store — BOTH modes. dbo.BackgroundRuns + its guarded state-transition procs live in
        // THIS app's OWN business DB (app-operational state, per the CENTRAL rule). The Gateway registers the
        // primitive (AddBackgroundRuns) unconditionally; this migration gives it its table. Static DDL, no
        // per-app token → a verbatim asset. (The C# side is Asdamir.Data.BackgroundRuns — pulled in via the pin.)
        written += WriteAsset(appRoot, $"db/migrations/V{model.BackgroundRunsStamp}__background_runs.sql", dbIsOracle ? "BackgroundRunsOracle.sql" : "BackgroundRuns.sql");

        Console.WriteLine();
        // How this app was generated — the tool version, the mode, and which files are the framework's own.
        // `asdamir app doctor` reads it to tell, later, what the app is missing compared with a newer tool.
        var manifest = Path.Combine(appRoot, ManifestPath);
        if (!File.Exists(manifest))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(manifest)!);
            File.WriteAllText(manifest, System.Text.Json.JsonSerializer.Serialize(new
            {
                tool = ToolVersion,
                app = name,
                mode = isFreeMode ? "free" : "commercial",
                // The product of the AsdamirVault this app registers with: `new page` / `new feature` read it
                // to write their vault seeds in the same dialect as the registration script.
                vaultProvider = isFreeMode ? null : (vaultIsOracle ? "oracle" : "sqlserver"),
                // The product of the app's own database: `new entity` / `new feature` read it.
                database = dbIsOracle ? "oracle" : "sqlserver",
                billing = hasBilling,
                gateway = gatewayProject,
                server = serverProject,
                frameworkOwned = (_ownedThisRun ?? []).Order(StringComparer.Ordinal).ToArray(),
            }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine);
            written++;
        }

        Console.WriteLine($"Done. {written} files written to '{appRoot}'.");
        Console.WriteLine();

        // Auto-configure the Gateway's dev user-secrets so the app is run-ready with no hand-editing (unless
        // --no-secrets). Secrets NEVER go to appsettings.json — always to user-secrets. Free mode: the Gateway
        // issues + validates its OWN JWT, so a fresh CSPRNG Jwt:Key is correct. Commercial: the Gateway holds
        // NO token-signing key — it validates against the public keys AppManagement publishes (JWKS) — and
        // gets its own service key (App:ServiceKeyPem) instead. ConnectionStrings:Default is written only when a real
        // password was supplied (masked prompt or a full --connection-string); an empty password keeps the
        // manual placeholder instruction.
        var gatewayCsproj = Path.Combine(appRoot, "src", gatewayProject, $"{gatewayProject}.csproj");
        var secrets = raw.NoSecrets
            ? SecretsResult.Skipped
            : ConfigureSecrets(gatewayCsproj, Path.Combine(appRoot, "src", serverProject, $"{serverProject}.csproj"), isFreeMode, hasRealSecret, connString, serviceKey.PrivatePem);

        // Create the database + apply migrations so the app is ready to run (unless --no-db). Reuses the SAME
        // journaled runner as `asdamir db apply --create-database` (no duplication) — CREATE DATABASE is
        // idempotent (IF DB_ID IS NULL), and the runner skips already-applied migrations. Needs a real
        // connection: an empty password (or --no-db) skips it and leaves the `db apply` step in next-steps.
        // A failure never leaves the user blind — the files are generated and the exact command is printed.
        var dbProvisioned = false;
        var dbAttempted = !raw.NoDb && hasRealSecret;
        if (dbAttempted)
        {
            Console.WriteLine("Setting up the database (db apply --create-database)…");
            Console.WriteLine();
            var appMigrations = new DirectoryInfo(Path.Combine(appRoot, "db", "migrations"));
            int dbExit;
            try
            {
                dbExit = dbIsOracle
                    ? await DbApplyCommand.RunAsync(connString, "localhost", "", "", "", appMigrations, createDatabase: false, "oracle")
                    : await DbApplyCommand.RunAsync(connString, "localhost", "", "", "", appMigrations, createDatabase: true);
            }
            catch (Exception ex) { dbExit = 1; Console.Error.WriteLine($"Database setup error: {ex.Message}"); }
            dbProvisioned = dbExit == 0;
            Console.WriteLine();
            if (!dbProvisioned)
            {
                Console.Error.WriteLine($"⚠️  Database setup did not complete (exit {dbExit}). The files ARE generated — finish it by hand:");
                Console.Error.WriteLine(dbIsOracle
                    ? $"      cd {name} && asdamir db apply --provider oracle --migrations db/migrations"
                    : $"      cd {name} && asdamir db apply --create-database --migrations db/migrations");
                Console.Error.WriteLine();
            }
        }

        if (isFreeMode)
        {
            // Free mode — self-contained app. The starter admin + menu + localization + config are seeded
            // into THIS app's OWN database by the free-mode migrations (applied by `db apply`); there is no
            // control plane to register against, and the Gateway issues + validates its own JWTs.
            PrintBox(
                "STARTER ADMIN — seeded into THIS app's OWN database, applied",
                "automatically by `asdamir db apply`. Change it after first sign-in.",
                $"  Email:    {adminEmail}",
                $"  Password: {adminPassword}");
            Console.WriteLine();
            if (dbProvisioned) Console.WriteLine("  ✓ Database created + all migrations applied (starter admin/menu/localization/config seeded).");
            PrintConfigured(secrets, hasRealSecret, isFreeMode);
            Console.WriteLine("Next steps (free mode — self-contained; no control plane):");
            var freeStep = 1;
            if (dbProvisioned)
            {
                Console.WriteLine($"  {freeStep++}. cd {name} && ./restart-{model.AppNameLower}.sh    # starts both tiers → open {model.ServerUrl}/ (the UI), sign in with the starter admin above");
            }
            else
            {
                Console.WriteLine($"  {freeStep++}. cd {name}");
                PrintManualSecretSteps(secrets, hasRealSecret, isFreeMode, gatewayProject, connSecretExample, ref freeStep);
                Console.WriteLine(dbIsOracle
                    ? $"  {freeStep++}. asdamir db apply --provider oracle --migrations db/migrations   # applies ALL migrations to the app's Oracle schema (reads ConnectionStrings:Default from the secret; the schema's user is created by a DBA)"
                    : $"  {freeStep++}. asdamir db apply --create-database --migrations db/migrations   # creates the DB + applies ALL migrations (reads ConnectionStrings:Default from the secret, or pass -S -d -U -P)");
                Console.WriteLine($"  {freeStep++}. ./restart-{model.AppNameLower}.sh              # starts both tiers → open {model.ServerUrl}/ (the UI) and sign in with the starter admin above");
            }
            Console.WriteLine();
            Console.WriteLine($"  Optional: dotnet build {name}.sln && dotnet test {name}.sln  ·  add a feature: asdamir new feature <Name> --fields \"...\"  ·  undo: asdamir rollback app {name}");
        }
        else
        {
        PrintBox(
            "STARTER ADMIN — seeded into AsdamirVault (scoped by this app's AppId)",
            "when you run register_" + model.AppNameLower + ".sql. Change it after first sign-in.",
            $"  Email:    {adminEmail}",
            $"  Password: {adminPassword}");
        Console.WriteLine("  If this e-mail already belongs to a user in AsdamirVault (another app's user, a console operator),");
        Console.WriteLine("  no user is created: that person is granted Admin on this app and keeps the password they have.");
        Console.WriteLine("  The registration script says which case it was.");
        Console.WriteLine();
        if (dbProvisioned) Console.WriteLine($"  ✓ App (business) database created + all migrations applied.");
        PrintConfigured(secrets, hasRealSecret, isFreeMode);
        Console.WriteLine("Next steps:");
        var step = 1;
        Console.WriteLine($"  {step++}. cd {name}");
        // Commercial: no shared Jwt:Key. The Gateway validates tokens against the public keys AppManagement
        // publishes at <AdminConsole:BaseUrl>/.well-known/jwks.json, so there is nothing to copy between hosts.
        PrintManualSecretSteps(secrets, hasRealSecret, isFreeMode, gatewayProject, connSecretExample, ref step);
        if (hasServiceKey && !secrets.ServiceKeySet)
        {
            // The public key is already in register_<app>.sql but its private half never reached the Gateway.
            Console.WriteLine($"  {step++}. ⚠️  The app's service key could not be stored. Before registering, generate a pair and wire both halves:");
            Console.WriteLine($"       asdamir secrets new-signing-key --out <dir>");
            Console.WriteLine($"       private key → src/{gatewayProject}: dotnet user-secrets set \"App:ServiceKeyPem\" \"$(cat <dir>/{SecretsCommand.SigningKeyFileName})\"");
            Console.WriteLine($"       public key  → replace @ServicePublicKeyPem in db/admin-onboarding/register_{model.AppNameLower}.sql");
        }
        else if (!hasServiceKey)
        {
            Console.WriteLine($"  {step++}. (Optional, recommended) Give the app its own service key — without it central log forwarding is off:");
            Console.WriteLine($"       asdamir secrets new-signing-key --out <dir>");
            Console.WriteLine($"       private key → src/{gatewayProject}: dotnet user-secrets set \"App:ServiceKeyPem\" \"$(cat <dir>/{SecretsCommand.SigningKeyFileName})\"");
            Console.WriteLine($"       public key  → register it in AppManagement: PUT api/admin/apps/<appId>/service-key");
        }
        if (!dbProvisioned)
        {
            if (dbIsOracle) Console.WriteLine($"  {step++}. asdamir db apply --provider oracle --migrations db/migrations   # applies the app's own schema to its Oracle schema (reads ConnectionStrings:Default from the secret, or ConnectionStrings__Default from the environment)");
            else Console.WriteLine($"  {step++}. asdamir db apply --create-database --migrations db/migrations   # creates the app's own (business) DB (reads ConnectionStrings:Default from the secret, or pass -S -d -U -P)");
        }
        // The registration script ships with a placeholder client secret and REFUSES to run (THROW) until it
        // is replaced — so the step that replaces it has to be here, before the step that runs the script.
        Console.WriteLine($"  {step++}. Put the app's ENCRYPTED client secret into db/admin-onboarding/register_{model.AppNameLower}.sql");
        Console.WriteLine($"     (replace the <REPLACE_ME …> value of {(vaultIsOracle ? "v_secret" : "@ClientSecretEnc")} — the script aborts while the placeholder is there):");
        Console.WriteLine($"       asdamir secrets encrypt --value \"<a raw client secret, 20+ chars>\" --key \"<AppManagement's Security:EncryptionKey>\"");
        Console.WriteLine($"  {step++}. Register + seed in AppManagement: run db/admin-onboarding/register_{model.AppNameLower}.sql");
        Console.WriteLine($"     against AsdamirVault — registers the app + seeds its users/roles/permissions/menus/config/localization (AppId-scoped).");
        Console.WriteLine($"     Then run db/admin-onboarding/seed_app_address.sql the same way: App:PublicUrl,");
        Console.WriteLine($"     where a password-reset mail links to — seed_app_texts.sql: the pages' texts — and seed_second_step.sql: the second step's settings and texts.");
        Console.WriteLine($"     `asdamir db apply --migrations db/admin-onboarding` runs them all, in order.");
        if (vaultIsOracle)
            Console.WriteLine($"     The vault is Oracle: asdamir db apply --provider oracle --migrations db/admin-onboarding   (connection in the ASDAMIR_VAULT_CONNECTION environment variable — this app's own connection is not used for that folder)");
        Console.WriteLine($"  {step++}. AppManagement must sign with an asymmetric key (Jwt:SigningKeyPem — `asdamir secrets new-signing-key`): this Gateway");
        Console.WriteLine($"     trusts only the keys it publishes. If AppManagement still signs with a shared Jwt:Key, every call after login is a 401.");
        Console.WriteLine($"  {step++}. ./restart-{model.AppNameLower}.sh              # starts both tiers → open {model.ServerUrl}/ (the UI)");
        Console.WriteLine();
        Console.WriteLine($"  Optional: dotnet build {name}.sln && dotnet test {name}.sln  ·  add a feature: asdamir new feature <Name> --fields \"...\"  ·  undo: asdamir rollback app {name}");
        }

        return ExitCodes.Success;
    }

    // ── Auto-configure the Gateway's dev user-secrets (run-ready out of the box) ────────────────────────
    private readonly record struct SecretsResult(bool Attempted, bool JwtSet, bool EncSet, bool ConnSet, bool ServiceKeySet, bool ErrorLogKeySet, string? Error)
    {
        public static readonly SecretsResult Skipped = new(false, false, false, false, false, false, null);
    }

    private static SecretsResult ConfigureSecrets(string gatewayCsproj, string serverCsproj, bool isFreeMode, bool hasRealSecret, string connStringWithSecret, string? serviceKeyPem)
    {
        if (!File.Exists(gatewayCsproj))
            return new SecretsResult(true, false, false, false, false, false, $"Gateway csproj not found ({gatewayCsproj})");

        var errors = new List<string>();
        bool Set(string key, string value, string? project = null)
        {
            var (ok, log) = RunUserSecretSet(project ?? gatewayCsproj, key, value);
            if (!ok) errors.Add($"{key} ({log.Trim()})");
            return ok;
        }

        // Free mode → the Gateway owns its JWT, so a fresh 64-byte CSPRNG key is correct. Commercial → the
        // Gateway holds no token-signing key at all (it validates against AppManagement's published keys).
        var jwtSet = isFreeMode && Set("Jwt:Key", NewSecret(64));
        // Commercial → the app's own service private key (signs the tokens it presents to AppManagement).
        var serviceKeySet = serviceKeyPem is not null && Set("App:ServiceKeyPem", serviceKeyPem);
        // At-rest encryption key (≥32 chars) — REQUIRED by the Gateway; a fresh CSPRNG key is fine for both modes.
        var encSet = Set("Security:EncryptionKey", NewSecret(32));
        // Free mode → the secret the Server signs its error-log requests with, the same one in both tiers.
        var errorLogKey = isFreeMode ? NewSecret(48) : null;
        var errorLogKeySet = errorLogKey is not null && Set("ErrorLog:ServerKey", errorLogKey) && Set("ErrorLog:ServerKey", errorLogKey, serverCsproj);
        // The connection string carries the real password only when one was supplied; otherwise it's left manual.
        var connSet = hasRealSecret && Set("ConnectionStrings:Default", connStringWithSecret);

        return new SecretsResult(true, jwtSet, encSet, connSet, serviceKeySet, errorLogKeySet, errors.Count == 0 ? null : string.Join("; ", errors));
    }

    /// <summary>A base64 CSPRNG secret from <paramref name="bytes"/> random bytes (64 → an 88-char Jwt:Key,
    /// 32 → a 44-char encryption key — both well over their minimums).</summary>
    private static string NewSecret(int bytes)
        => Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(bytes));

    /// <summary>Shells out to <c>dotnet user-secrets set</c> for the Gateway project. Uses ArgumentList so the
    /// secret value + csproj path need no shell quoting, and captures output so a failure can fall back to the
    /// printed manual instruction. The secret is never echoed to the console by us.</summary>
    private static (bool ok, string log) RunUserSecretSet(string gatewayCsproj, string key, string value)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("dotnet")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            psi.ArgumentList.Add("user-secrets");
            psi.ArgumentList.Add("set");
            psi.ArgumentList.Add(key);
            psi.ArgumentList.Add(value);
            psi.ArgumentList.Add("--project");
            psi.ArgumentList.Add(gatewayCsproj);
            using var p = System.Diagnostics.Process.Start(psi)!;
            var outp = p.StandardOutput.ReadToEnd();
            var err = p.StandardError.ReadToEnd();
            p.WaitForExit();
            return (p.ExitCode == 0, p.ExitCode == 0 ? "" : (err + outp));
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    /// <summary>Prints the "✓ configured" summary line for whatever secrets were written.</summary>
    /// <summary>
    /// Prints <paramref name="lines"/> in a frame whose right edge lines up on every line: the frame is as wide as
    /// its longest line (at least 73 columns). The two boxes used to have fixed borders, and a line longer than the
    /// frame lost its right edge — on every `new app`, in the demo video on asdamir.com too.
    /// </summary>
    /// <param name="lines">The lines, without the frame.</param>
    internal static void PrintBox(params string[] lines)
    {
        foreach (var line in BoxLines(lines)) Console.WriteLine(line);
    }

    /// <summary>The framed lines <see cref="PrintBox"/> writes (kept apart so a test can measure them).</summary>
    /// <param name="lines">The lines, without the frame.</param>
    /// <returns>The top border, one framed line per input line, the bottom border.</returns>
    internal static IReadOnlyList<string> BoxLines(params string[] lines)
    {
        var inner = Math.Max(73, lines.Max(l => l.Length) + 4);
        var framed = new List<string> { "  ┌" + new string('─', inner) + "┐" };
        framed.AddRange(lines.Select(l => "  │  " + l.PadRight(inner - 2) + "│"));
        framed.Add("  └" + new string('─', inner) + "┘");
        return framed;
    }

    private static void PrintConfigured(SecretsResult s, bool hasRealSecret, bool isFreeMode)
    {
        if (!s.Attempted) return;  // --no-secrets → say nothing (the manual steps are printed below)
        var set = new List<string>();
        if (s.JwtSet) set.Add("Jwt:Key");
        if (s.ServiceKeySet) set.Add("App:ServiceKeyPem");
        if (s.EncSet) set.Add("Security:EncryptionKey");
        if (s.ConnSet) set.Add("ConnectionStrings:Default");
        if (set.Count > 0)
            Console.WriteLine($"  ✓ Configured Gateway dev user-secrets: {string.Join(" + ", set)}.");
        if (s.ErrorLogKeySet)
            Console.WriteLine("  ✓ Configured in both tiers: ErrorLog:ServerKey (the Server's errors reach the Error Monitoring page with it).");
        if (s.Error is not null)
            Console.WriteLine($"  ⚠️  Some user-secrets could not be set ({s.Error}) — set them by hand (see below).");
        Console.WriteLine();
    }

    /// <summary>Prints the manual `user-secrets set` steps ONLY for what auto-config could NOT do (an empty
    /// password → ConnectionStrings; a failed/skipped run → all of them), bumping the step counter.</summary>
    private static void PrintManualSecretSteps(SecretsResult s, bool hasRealSecret, bool isFreeMode, string gatewayProject, string connSecretExample, ref int step)
    {
        // Fully skipped (--no-secrets) or a hard failure → print the whole secret block.
        if (!s.Attempted || (!s.EncSet && s.Error is not null))
        {
            Console.WriteLine($"  {step++}. Dev secrets (NEVER in appsettings.json) — cd src/{gatewayProject}, then:");
            if (isFreeMode)
                Console.WriteLine($"     dotnet user-secrets set \"Jwt:Key\" \"<a 64+ byte random key>\"    # the Gateway issues+validates its own JWT");
            Console.WriteLine($"     dotnet user-secrets set \"Security:EncryptionKey\" \"<a 32+ char random key>\"");
            Console.WriteLine($"     dotnet user-secrets set \"ConnectionStrings:Default\" \"{connSecretExample}\"    # then cd ../..");
            if (isFreeMode)
                Console.WriteLine($"     dotnet user-secrets set \"ErrorLog:ServerKey\" \"<a 32+ char random key>\"    # the SAME value in src/{gatewayProject} and in the Server project; without it the Server's errors stay in its log file");
            return;
        }
        // Configured, but the connection string was left manual (empty password).
        if (!s.ConnSet)
            Console.WriteLine($"  {step++}. Set the DB connection (empty password entered): cd src/{gatewayProject} && dotnet user-secrets set \"ConnectionStrings:Default\" \"{connSecretExample}\" && cd ../..");
    }

    private static int WriteAsset(string appRoot, string relPath, string assetName)
    {
        var target = Path.Combine(appRoot, relPath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (File.Exists(target)) { Console.WriteLine($"  SKIP (exists): {relPath}"); return 0; }
        File.WriteAllText(target, TemplateRenderer.ReadAsset(assetName));
        Console.WriteLine($"  WROTE: {relPath}");
        return 1;
    }

    // Like WriteAsset, but renders a .sbn template against the model first (for assets that carry
    // placeholders — e.g. the free-mode seed needs AppName / AdminEmail / AdminPasswordHash).
    private static int WriteRendered(string appRoot, string relPath, string templateName, object model)
    {
        var target = Path.Combine(appRoot, relPath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (File.Exists(target)) { Console.WriteLine($"  SKIP (exists): {relPath}"); return 0; }
        File.WriteAllText(target, TemplateRenderer.Render(templateName, model));
        NoteOwned(relPath, templateName);
        Console.WriteLine($"  WROTE: {relPath}");
        return 1;
    }

    /// <summary>
    /// Validates every name-like <c>new app</c> input; returns the message for the first one that is not
    /// usable, or null when all are.
    /// </summary>
    /// <param name="serverProject">The Server project name (also its folder and namespace).</param>
    /// <param name="gatewayProject">The Gateway project name (also its folder and namespace).</param>
    /// <param name="database">The app database name.</param>
    /// <param name="dbServer">The SQL Server host.</param>
    /// <param name="ns">The root namespace.</param>
    /// <param name="gatewayUrl">The Gateway base URL.</param>
    /// <param name="explicitConnString">A full <c>--connection-string</c>, or empty when it is composed from the parts.</param>
    /// <returns>An error message, or null.</returns>
    internal static string? ValidateInputs(
        string serverProject, string gatewayProject, string database, string dbServer, string ns, string gatewayUrl,
        string explicitConnString)
    {
        if (!NameArgument.IsValidDotted(serverProject))
            return $"--server-name '{serverProject}' is not a valid project name (dot-separated PascalCase identifiers, e.g. Orders.Server).";
        if (!NameArgument.IsValidDotted(gatewayProject))
            return $"--api-name '{gatewayProject}' is not a valid project name (dot-separated PascalCase identifiers, e.g. Orders.Gateway).";
        if (string.Equals(serverProject, gatewayProject, StringComparison.OrdinalIgnoreCase))
            return $"--server-name and --api-name are both '{serverProject}' — the two tiers need different project names.";
        if (!NameArgument.IsValidDotted(ns))
            return $"--namespace '{ns}' is not a valid namespace (dot-separated PascalCase identifiers, e.g. Acme.Orders).";

        // The database name and host are only COMPOSED into a connection string when no full
        // --connection-string was given; with one, the name is display-only but still printed into shell
        // commands, so it is validated either way.
        if (!NameArgument.IsValidDatabaseName(database))
            return $"--database '{database}' is not a valid database name (letters, digits and underscores; a letter or underscore first).";
        if (string.IsNullOrWhiteSpace(explicitConnString)
            && !System.Text.RegularExpressions.Regex.IsMatch(dbServer, @"^[A-Za-z0-9_.\\,:-]+$"))
            return $"--db-server '{dbServer}' is not a valid SQL Server host (host, host\\instance or host,port).";

        if (!Uri.TryCreate(gatewayUrl, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || gatewayUrl.IndexOfAny(['"', '\'', ' ', '\\', '`', '$', ';']) >= 0)
            return $"--gateway-url '{gatewayUrl}' is not a valid absolute http(s) URL.";

        return null;
    }

    /// <summary>A deliberately loose e-mail check: enough to keep the value inside a SQL literal and a console
    /// box, not an RFC 5322 validator (the account's real validation is the sign-in itself).</summary>
    /// <param name="email">The candidate address.</param>
    /// <returns>True when the address has one <c>@</c> with text on both sides and no whitespace/control characters.</returns>
    internal static bool IsPlausibleEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 256) return false;
        if (email.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return false;
        var at = email.IndexOf('@');
        return at > 0 && at == email.LastIndexOf('@') && at < email.Length - 1;
    }

    // SQL auth (portable to Linux/macOS/containers) — NOT Trusted_Connection, which is Windows-only and breaks
    // a cross-platform dev/CI setup. An empty password becomes a clear <your-password> placeholder; either way a
    // real secret is routed to user-secrets, never written to appsettings.json (see the caller).
    private static string ComposeConnString(string server, string database, string user, string password) =>
        $"Server={server},1433;Database={database};User Id={(string.IsNullOrWhiteSpace(user) ? "sa" : user)};" +
        $"Password={(string.IsNullOrEmpty(password) ? "<your-password>" : password)};TrustServerCertificate=True;";

    private static string FirstNonEmpty(string flagValue, Func<string> fallback) =>
        string.IsNullOrWhiteSpace(flagValue) ? fallback() : flagValue.Trim();

    private static string Ask(bool interactive, string label, string defaultValue)
    {
        if (!interactive) return defaultValue;
        Console.Write($"{label} [{defaultValue}]: ");
        var input = Console.ReadLine();
        return string.IsNullOrWhiteSpace(input) ? defaultValue : input.Trim();
    }

    /// <summary>Reads a secret from the console WITHOUT echoing it (masked). Falls back to a plain read when
    /// no interactive console is attached (redirected input). Enter with nothing typed returns empty.</summary>
    private static string AskSecret(string label)
    {
        Console.Write($"{label}: ");
        try
        {
            var buffer = new System.Text.StringBuilder();
            while (true)
            {
                var key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter) { Console.WriteLine(); break; }
                if (key.Key == ConsoleKey.Backspace)
                {
                    if (buffer.Length > 0) buffer.Length--;
                    continue;
                }
                if (!char.IsControl(key.KeyChar)) buffer.Append(key.KeyChar);
            }
            return buffer.ToString();
        }
        catch (InvalidOperationException)
        {
            // Input redirected / no console — fall back to a normal line read.
            return Console.ReadLine()?.Trim() ?? "";
        }
    }
}
