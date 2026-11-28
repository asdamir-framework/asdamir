// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

namespace Asdamir.Tools.Commands;

/// <summary>
/// Where a command that works on AsdamirVault gets its connection string: the <c>--connection</c> flag, or —
/// when the flag is not given — the <see cref="EnvironmentVariable"/> environment variable.
/// <para>
/// A connection string carries a password. As a command-line argument it is visible in the process list and
/// kept in shell history; an environment variable is neither. The flag still wins, so a script that passes
/// one keeps working, and a command says so on standard error whenever it took the connection from the
/// environment — an ambient variable must never decide silently which database is worked on.
/// </para>
/// <para>
/// Deliberately NOT used by the commands that work on an application's own database (<c>db apply</c> has its
/// own resolution; <c>rollback</c> drops tables and must be told its target on the command line).
/// </para>
/// </summary>
internal static class VaultConnection
{
    /// <summary>The environment variable read when <c>--connection</c> is not given.</summary>
    public const string EnvironmentVariable = "ASDAMIR_VAULT_CONNECTION";

    /// <summary>Text for an option description.</summary>
    public const string OptionHint = $"Default: the ${EnvironmentVariable} environment variable (keeps the password off the command line).";

    /// <summary>Returns the flag's value, or the environment variable's when the flag is empty (and says so).</summary>
    /// <param name="flag">The value of <c>--connection</c>, possibly null or empty.</param>
    /// <returns>The connection string, or an empty string when neither source has one.</returns>
    public static string Resolve(string? flag)
    {
        if (!string.IsNullOrWhiteSpace(flag)) return flag;
        var fromEnvironment = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(fromEnvironment)) return "";
        Console.Error.WriteLine($"Connection: from the {EnvironmentVariable} environment variable.");
        return fromEnvironment;
    }
}
