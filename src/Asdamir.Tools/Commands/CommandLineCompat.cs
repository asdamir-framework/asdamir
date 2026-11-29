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

// ─────────────────────────────────────────────────────────────────────────────────────────────────────────
// READ THIS BEFORE "FIXING" A COMMAND FILE: `Option<T>`, `Argument<T>`, `InvocationContext`, `SetHandler`,
// `AddCommand`, `GetValueForOption` in this namespace are NOT System.CommandLine's. They are the types below.
//
// The CLI was written against System.CommandLine 2.0.0-beta4 (2022). The stable 2.0 line renamed or removed
// nearly every member the commands use (constructors taking a description and a default, `IsRequired`,
// `SetHandler`, `InvocationContext`, `AddCommand`, `GetValueForOption`, the middleware pipeline). Rewriting
// ~450 call sites in 22 files in one change would have put the exit-code contract — the thing build gates
// depend on — at risk for no gain a user could see. Instead the old spelling is implemented HERE, once, on
// top of the stable library. A type declared in this namespace wins over one imported by `using`, so the
// command files compile unchanged.
//
// New code may use either spelling. If the shim is ever removed, remove it one command at a time and re-run
// the exit-code matrix (ExitCodeContractTests) after each.
// ─────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>An option declared the pre-2.0 way: aliases, an optional default, a description.</summary>
/// <typeparam name="T">The option's value type.</typeparam>
internal sealed class Option<T> : System.CommandLine.Option<T>
{
    public Option(string name, string? description = null) : base(name) => Description = description;

    public Option(string name, Func<T> getDefaultValue, string? description = null) : base(name)
    {
        Description = description;
        DefaultValueFactory = _ => getDefaultValue();
    }

    public Option(string[] aliases, string? description = null) : base(aliases[0], aliases[1..]) => Description = description;

    public Option(string[] aliases, Func<T> getDefaultValue, string? description = null) : base(aliases[0], aliases[1..])
    {
        Description = description;
        DefaultValueFactory = _ => getDefaultValue();
    }

    /// <summary>The option must be given. (<c>Required</c> in the stable library.)</summary>
    public bool IsRequired { get => Required; set => Required = value; }
}

/// <summary>An argument declared the pre-2.0 way.</summary>
/// <typeparam name="T">The argument's value type.</typeparam>
internal sealed class Argument<T> : System.CommandLine.Argument<T>
{
    public Argument(string name, string? description = null) : base(name) => Description = description;

    public Argument(string name, Func<T> getDefaultValue, string? description = null) : base(name)
    {
        Description = description;
        DefaultValueFactory = _ => getDefaultValue();
    }
}

/// <summary>What a handler is given: the parsed command line, and where it leaves its exit code.</summary>
internal sealed class InvocationContext(ParseResult parseResult, CancellationToken cancellationToken)
{
    /// <summary>The parsed command line.</summary>
    public ParseResult ParseResult { get; } = parseResult;

    /// <summary>The process exit code. A handler assigns it; it is what the command returns.</summary>
    public int ExitCode { get; set; }

    /// <summary>Signalled when the invocation is cancelled (Ctrl+C).</summary>
    public CancellationToken CancellationToken { get; } = cancellationToken;

    /// <summary>The token above, under the name the beta gave it.</summary>
    public CancellationToken GetCancellationToken() => CancellationToken;
}

/// <summary>The pre-2.0 member names, on the stable library's types.</summary>
internal static class CommandLineCompat
{
    public static void AddCommand(this Command command, Command subcommand) => command.Subcommands.Add(subcommand);

    public static void AddOption(this Command command, Option option) => command.Options.Add(option);

    public static void AddArgument(this Command command, Argument argument) => command.Arguments.Add(argument);

    /// <summary>Registers an asynchronous handler. Its exit code is whatever it left in <see cref="InvocationContext.ExitCode"/>.</summary>
    public static void SetHandler(this Command command, Func<InvocationContext, Task> handler)
        => command.SetAction(async (parseResult, cancellationToken) =>
        {
            var context = new InvocationContext(parseResult, cancellationToken);
            await handler(context).ConfigureAwait(false);
            return context.ExitCode;
        });

    /// <summary>Registers a synchronous handler. Its exit code is whatever it left in <see cref="InvocationContext.ExitCode"/>.</summary>
    public static void SetHandler(this Command command, Action<InvocationContext> handler)
        => command.SetAction(parseResult =>
        {
            var context = new InvocationContext(parseResult, CancellationToken.None);
            handler(context);
            return context.ExitCode;
        });

    public static T? GetValueForOption<T>(this ParseResult parseResult, System.CommandLine.Option<T> option) => parseResult.GetValue(option);

    // Non-nullable, as in the beta: an argument the parser accepted has a value (given or default).
    public static T GetValueForArgument<T>(this ParseResult parseResult, System.CommandLine.Argument<T> argument) => parseResult.GetValue(argument)!;
}
