// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.Globalization;
using System.Text;

namespace Asdamir.Core.Validation;

/// <summary>A rule of a <see cref="PasswordPolicy"/> that a password can fail.</summary>
public enum PasswordRule
{
    /// <summary>Fewer characters than <see cref="PasswordPolicy.MinLength"/>.</summary>
    TooShort,

    /// <summary>No upper-case letter while <see cref="PasswordPolicy.RequireUppercase"/> is on.</summary>
    MissingUppercase,

    /// <summary>No lower-case letter while <see cref="PasswordPolicy.RequireLowercase"/> is on.</summary>
    MissingLowercase,

    /// <summary>No digit while <see cref="PasswordPolicy.RequireDigit"/> is on.</summary>
    MissingDigit,

    /// <summary>No character that is neither a letter, a digit nor white space while <see cref="PasswordPolicy.RequireSymbol"/> is on.</summary>
    MissingSymbol,
}

/// <summary>
/// The rules a NEW password must meet: a minimum length and, each switchable, an upper-case letter, a
/// lower-case letter, a digit and a symbol. It is checked where a password is SET (created, reset,
/// changed) — never at sign-in, so tightening it locks nobody out; it applies from each user's next change.
/// <para>The settings are read by name (<see cref="MinLengthKey"/> …) from wherever the host keeps its
/// settings — a control plane from the app's rows, a self-contained app from its configuration — so one
/// name means one thing everywhere. A missing or unreadable value keeps the default for that rule
/// (<see cref="Default"/>: 8 characters, no composition rule), and the length is held between
/// <see cref="Floor"/> and <see cref="Ceiling"/>: a setting cannot make a policy weaker than the floor.</para>
/// <para>Characters are counted as Unicode scalar values and classified with the Unicode categories, so
/// "Ş" is an upper-case letter and an emoji is one character.</para>
/// </summary>
/// <param name="MinLength">The fewest characters a password may have.</param>
/// <param name="RequireUppercase">Whether an upper-case letter is required.</param>
/// <param name="RequireLowercase">Whether a lower-case letter is required.</param>
/// <param name="RequireDigit">Whether a digit is required.</param>
/// <param name="RequireSymbol">Whether a character that is neither a letter, a digit nor white space is required.</param>
public sealed record PasswordPolicy(
    int MinLength,
    bool RequireUppercase,
    bool RequireLowercase,
    bool RequireDigit,
    bool RequireSymbol)
{
    /// <summary>Setting name for <see cref="MinLength"/>.</summary>
    public const string MinLengthKey = "Password:MinLength";

    /// <summary>Setting name for <see cref="RequireUppercase"/>.</summary>
    public const string RequireUppercaseKey = "Password:RequireUppercase";

    /// <summary>Setting name for <see cref="RequireLowercase"/>.</summary>
    public const string RequireLowercaseKey = "Password:RequireLowercase";

    /// <summary>Setting name for <see cref="RequireDigit"/>.</summary>
    public const string RequireDigitKey = "Password:RequireDigit";

    /// <summary>Setting name for <see cref="RequireSymbol"/>.</summary>
    public const string RequireSymbolKey = "Password:RequireSymbol";

    /// <summary>The shortest minimum a setting can ask for; a lower value is raised to it.</summary>
    public const int Floor = 8;

    /// <summary>The longest minimum a setting can ask for; a higher value is lowered to it.</summary>
    public const int Ceiling = 128;

    /// <summary>The policy with no setting: at least <see cref="Floor"/> characters, no composition rule.</summary>
    public static PasswordPolicy Default { get; } = new(Floor, false, false, false, false);

    /// <summary>
    /// Reads the policy through <paramref name="read"/>, which returns a setting's value by name (or null).
    /// A missing or unreadable value keeps that rule's default; the length is brought into
    /// [<see cref="Floor"/>, <see cref="Ceiling"/>].
    /// </summary>
    /// <param name="read">Returns the value stored under a setting name, or null when there is none.</param>
    public static PasswordPolicy From(Func<string, string?> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        var length = int.TryParse(read(MinLengthKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
            ? Math.Clamp(n, Floor, Ceiling)
            : Default.MinLength;
        return new PasswordPolicy(
            length,
            Flag(read(RequireUppercaseKey)),
            Flag(read(RequireLowercaseKey)),
            Flag(read(RequireDigitKey)),
            Flag(read(RequireSymbolKey)));
    }

    /// <summary>Every rule <paramref name="password"/> fails, in declaration order; empty when it meets the policy.</summary>
    /// <param name="password">The new password, as typed.</param>
    public IReadOnlyList<PasswordRule> Check(string? password)
    {
        password ??= string.Empty;
        var length = 0;
        bool upper = false, lower = false, digit = false, symbol = false;
        foreach (var rune in password.EnumerateRunes())
        {
            length++;
            if (Rune.IsUpper(rune)) upper = true;
            else if (Rune.IsLower(rune)) lower = true;
            else if (Rune.IsDigit(rune)) digit = true;
            else if (!Rune.IsLetter(rune) && !Rune.IsWhiteSpace(rune)) symbol = true;
        }

        var failed = new List<PasswordRule>();
        if (length < MinLength) failed.Add(PasswordRule.TooShort);
        if (RequireUppercase && !upper) failed.Add(PasswordRule.MissingUppercase);
        if (RequireLowercase && !lower) failed.Add(PasswordRule.MissingLowercase);
        if (RequireDigit && !digit) failed.Add(PasswordRule.MissingDigit);
        if (RequireSymbol && !symbol) failed.Add(PasswordRule.MissingSymbol);
        return failed;
    }

    private static bool Flag(string? value) => bool.TryParse(value?.Trim(), out var b) && b;
}
