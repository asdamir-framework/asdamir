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
using System.CommandLine.Help;
using Asdamir.Tools.Commands;

namespace Asdamir.Tools;

/// <summary>
/// Entry point for the `framework` dotnet tool.
///
/// Today: working commands — `asdamir new app`, `new entity`, `new page`,
/// `new module`, `add field`, `audit lint`, and `db apply`. The `new app` command
/// bootstraps a complete managed-app skeleton (Blazor Server + REST Gateway + tests +
/// sln + migrations including the full DB schema + AdminConsole onboarding script)
/// wired into the AdminConsole orchestration pattern. `db apply` creates the database
/// and runs those migrations against SQL Server.
///
/// Roadmap (per the asdamir audit plan):
///   asdamir new app      ← shipped
///   asdamir new mobile   ← shipped (MAUI Blazor Hybrid: Mobile + Shared + Data + tests)
///   asdamir new entity   ← shipped
///   asdamir new page     ← shipped
///   asdamir new module   ← shipped
///   asdamir add field    ← shipped
///   asdamir audit lint   ← shipped
///   asdamir db apply     ← shipped (create database + run *.sql migrations)
/// </summary>
public static class Program
{
    public static async Task<int> Main(string[] args) => await RunAsync(args);

    /// <summary>
    /// The real entry point, separated from <see cref="Main"/> so tests can drive the ACTUAL parse-and-invoke
    /// path rather than a helper that resembles it. The exit-code contract of <c>audit verify-archive</c> is
    /// only observable here — the cases it exists to catch are answered by the parser, before any handler runs,
    /// so a test that calls the handler directly can never see them.
    /// </summary>
    /// <param name="args">The raw command-line arguments.</param>
    /// <returns>The process exit code.</returns>
    internal static async Task<int> RunAsync(string[] args)
    {
        var handlerReached = new HandlerReached();
        var root = BuildRootCommand(handlerReached);

        // Parse first, then decide. (System.CommandLine 2.0 has no middleware pipeline; the three things the
        // beta's middleware did — refuse a command line with errors, print it WITHOUT its values, and turn an
        // escaping exception into a one-line message — are done here, in the open.)
        var parseResult = root.Parse(args);

        // A command line the parser could not make sense of never reaches a handler. Its report is written by
        // us, not by the library: the library echoes every token it could not place, and after a mistyped
        // subcommand those tokens are the VALUES of the flags that followed — a connection string, a key.
        if (parseResult.Errors.Count > 0)
        {
            WriteRedactedParseErrors(parseResult);
            return ExitCodes.Usage;
        }

        // "Reached a handler" means the action about to run is the COMMAND'S OWN. `--help` and `--version`
        // parse without errors too, but what runs for them is the library's action: they print and answer 0,
        // and a script that reads 0 as "the gate passed" must not be able to get it from a help screen. Those
        // exit Usage, as they always have (the last line of this method).
        var own = parseResult.CommandResult.Command.Action;
        handlerReached.Value = own is not null && ReferenceEquals(parseResult.Action, own);
        int exitCode;
        try
        {
            exitCode = await parseResult.InvokeAsync(new InvocationConfiguration
            {
                // Ours, below: the library's handler prints the full exception with its stack trace.
                EnableDefaultExceptionHandler = false,
                Output = Console.Out,
                Error = Console.Error,
            });
        }
        catch (Exception ex)
        {
            handlerReached.Value = false;

            // A value the parser accepted but could not convert when the handler asked for it is still the
            // caller's mistake, not ours.
            if (IsArgumentBindingFailure(ex))
            {
                Console.Error.Write(ex.Message + Environment.NewLine);
                return ExitCodes.Usage;
            }

            // No stack trace: in an audit tool it leaks absolute paths and internals, and it reads as a crash.
            Console.Error.Write($"asdamir: {ex.GetType().Name}: {ex.Message}{Environment.NewLine}");
            Console.Error.Write(
                "This is an internal error, not a usage problem — please report it with the command line you ran."
                + Environment.NewLine);
            return ExitCodes.Internal;
        }

        return handlerReached.Value ? exitCode : exitCode is ExitCodes.Internal ? exitCode : ExitCodes.Usage;
    }

    /// <summary>
    /// The whole command tree. Separate from <see cref="RunAsync"/> so a test can ENUMERATE every command that
    /// has a handler and assert each one is under the exit-code contract — a list of commands kept by hand in
    /// a test is a list a new command can be left off (as <c>audit verify-signatures</c> was).
    /// </summary>
    /// <param name="handlerReached">The per-invocation "a handler ran" flag.</param>
    /// <returns>The root command.</returns>
    internal static RootCommand BuildRootCommand(HandlerReached handlerReached)
        => new("asdamir — scaffolding and code generation for Asdamir")
        {
            BuildNewCommand(),
            BuildAddCommand(),
            RollbackCommand.Build(),
            BuildAuditCommand(handlerReached),
            BuildDbCommand(),
            BuildLocalizationCommand(),
            BuildAppCommand(),
            SecretsCommand.Build(),
        };

    /// <summary>
    /// True when the exception came from System.CommandLine converting a token to the option's declared type
    /// — i.e. the user's argument was the wrong shape, not a fault in the command.
    /// </summary>
    /// <remarks>
    /// Detected by where it was THROWN rather than by its type: <see cref="InvalidOperationException"/> is far
    /// too common to treat as "usage" on type alone, and mislabelling a real internal fault as the user's typo
    /// sends them to fix the wrong thing. The stack-frame check is narrow and, if the binder is ever
    /// restructured, fails toward <see cref="ExitCodes.Internal"/> — a wrong-but-loud answer rather than a
    /// wrong-and-reassuring one.
    /// </remarks>
    /// <param name="ex">The exception that escaped the invocation.</param>
    /// <returns>True when this is an argument-binding failure.</returns>
    /// <summary>
    /// Prints parse errors without echoing argument VALUES, then the help of the command that was reached.
    /// <para>
    /// The parser's default report says <c>Unrecognized command or argument '&lt;token&gt;'</c> for every
    /// token it could not place. After a mistyped (or not-yet-installed) subcommand that is the whole rest of
    /// the line, so <c>--connection "…Password=…"</c> and <c>--key …</c> were printed to the terminal — it
    /// happened with a real password. What is shown instead: an option's NAME (the part before <c>=</c> or
    /// <c>:</c>), and a bare word only when it stands where a subcommand was expected and looks like one. Any
    /// other token is counted, not shown.
    /// </para>
    /// </summary>
    private static void WriteRedactedParseErrors(ParseResult result)
    {
        var error = Console.Error;
        var unmatched = result.UnmatchedTokens;
        var unmatchedMessages = unmatched
            .Select(t => result.Errors.FirstOrDefault(e => e.Message.Contains($"'{t}'", StringComparison.Ordinal))?.Message)
            .Where(m => m is not null).ToHashSet();

        foreach (var parseError in result.Errors)
            if (!unmatchedMessages.Contains(parseError.Message))
                error.Write(parseError.Message + Environment.NewLine);

        var hidden = 0;
        var subcommandExpected = result.CommandResult.Command.Subcommands.Count > 0;
        for (var i = 0; i < unmatched.Count; i++)
        {
            var token = unmatched[i];
            if (token.StartsWith('-'))
            {
                var cut = token.IndexOfAny(['=', ':']);
                error.Write($"Unrecognized option '{(cut > 0 ? token[..cut] : token)}'.{Environment.NewLine}");
            }
            else if (i == 0 && subcommandExpected && LooksLikeACommandName(token))
            {
                error.Write($"Unrecognized command '{token}'.{Environment.NewLine}");
            }
            else
            {
                hidden++;
            }
        }

        if (hidden > 0)
            error.Write(
                $"{hidden} further argument(s) could not be placed and are not shown (they may be values).{Environment.NewLine}");

        error.Write(Environment.NewLine);
        // The help of the command the parser stopped at, to standard output (the errors went to standard error).
        result.InvocationConfiguration.Output = Console.Out;
        new HelpAction().Invoke(result);
    }

    private static bool LooksLikeACommandName(string token)
        => token.Length is > 0 and <= 40
           && token.All(c => c is >= 'a' and <= 'z' or '-')
           && token[0] != '-' && token[^1] != '-';

    private static bool IsArgumentBindingFailure(Exception ex)
        => ex is InvalidOperationException
           // Raised BY the library (the handler asked for a value it could not produce) — not merely passing
           // through it: every handler runs under the library's invoke frames, so the stack trace is no test.
           && (ex.TargetSite?.DeclaringType?.Namespace?.StartsWith("System.CommandLine", StringComparison.Ordinal) ?? false);

    private static Command BuildDbCommand()
    {
        var dbCmd = new Command("db", "Database operations — create the catalog and apply *.sql migrations against SQL Server.");
        dbCmd.AddCommand(DbApplyCommand.Build());
        return dbCmd;
    }

    private static Command BuildAppCommand()
    {
        var appCmd = new Command("app", "Manage apps registered in a company's AppManagement DB (via the running AdminConsole.Api).");
        appCmd.AddCommand(AppRegisterCommand.Build());
        appCmd.AddCommand(AppDoctorCommand.Build());
        appCmd.AddCommand(AppRemoveAdministrationCommand.Build());
        return appCmd;
    }

    private static Command BuildAuditCommand(HandlerReached handlerReached)
    {
        var auditCmd = new Command("audit", "Static checks against the Asdamir audit pattern set.");
        auditCmd.AddCommand(AuditLintCommand.Build());
        auditCmd.AddCommand(LocalizationCheckCommand.Build());
        auditCmd.AddCommand(PermissionPolicyCheckCommand.Build());
        auditCmd.AddCommand(SeedFormCheckCommand.Build());
        auditCmd.AddCommand(VerifyArchiveCommand.Build(handlerReached));
        auditCmd.AddCommand(VerifySignaturesCommand.Build());
        return auditCmd;
    }

    private static Command BuildLocalizationCommand()
    {
        var locCmd = new Command("localization", "Localization-completeness tooling — verify seeded keys against the live vault.");
        locCmd.AddCommand(LocalizationVerifyCommand.Build());
        return locCmd;
    }

    private static Command BuildNewCommand()
    {
        var newCmd = new Command("new", "Create a new app / mobile / entity / page / module from a template.");
        newCmd.AddCommand(AppCommand.Build());
        newCmd.AddCommand(MobileCommand.Build());
        newCmd.AddCommand(EntityCommand.Build());
        newCmd.AddCommand(PageCommand.Build());
        newCmd.AddCommand(FeatureCommand.Build());
        newCmd.AddCommand(ModuleCommand.Build());
        return newCmd;
    }

    private static Command BuildAddCommand()
    {
        var addCmd = new Command("add", "Patch an existing scaffold — e.g. append a field to an entity slice.");
        addCmd.AddCommand(AddFieldCommand.Build());
        return addCmd;
    }
}
