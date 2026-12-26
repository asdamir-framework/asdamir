// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

namespace Asdamir.Core.Authentication.TwoFactor;

/// <summary>Who must answer a second step when signing in to an application.</summary>
public enum SecondStepRequirement
{
    /// <summary>Nobody is made to; a person who set one up is still asked for it.</summary>
    None = 0,

    /// <summary>The application's administrators.</summary>
    Admins = 1,

    /// <summary>Everybody.</summary>
    All = 2,
}

/// <summary>The second-step methods. A new method (a passkey) is one more name here and one more implementation.</summary>
public static class SecondStepMethods
{
    /// <summary>A code from an authenticator app (RFC 6238). The default and the recommended one.</summary>
    public const string Totp = "totp";

    /// <summary>A single-use recovery code.</summary>
    public const string Recovery = "recovery";

    /// <summary>A code sent by SMS.</summary>
    public const string Sms = "sms";

    /// <summary>A code sent by e-mail — the weakest; never accepted from an administrator.</summary>
    public const string Email = "email";

    /// <summary>Every method, strongest first — the order a sign-in page offers them in.</summary>
    public static readonly IReadOnlyList<string> All = [Totp, Sms, Email, Recovery];
}

/// <summary>
/// What an application decided about the second step, read from ITS settings:
/// <see cref="RequiredKey"/> (<c>none</c> | <c>admins</c> | <c>all</c>) and <see cref="MethodsKey"/>
/// (a comma-separated subset of <c>totp,recovery,sms,email</c>).
/// <para>The installation's floor is applied by <see cref="For"/>, not by a setting, so an application can
/// tighten it and never loosen it: an authenticator app and a recovery code are always accepted from an
/// administrator, an e-mail code never is, and where the installation enforces the floor an administrator
/// always answers a second step.</para>
/// </summary>
/// <param name="Required">Who must answer a second step.</param>
/// <param name="Methods">The methods the application accepts.</param>
public sealed record SecondStepPolicy(SecondStepRequirement Required, IReadOnlyList<string> Methods)
{
    /// <summary>The setting that says who must answer a second step.</summary>
    public const string RequiredKey = "TwoFactor:Required";

    /// <summary>The setting that lists the accepted methods.</summary>
    public const string MethodsKey = "TwoFactor:Methods";

    /// <summary>The installation setting that says whether an administrator without a second step is made
    /// to set one up before getting in (<c>enforce</c>) or is let in and told to (<c>remind</c>, the seeded
    /// value — see the authentication guide for why).</summary>
    public const string AdminFloorKey = "TwoFactor:AdminFloor";

    /// <summary>True when the installation's value of <see cref="AdminFloorKey"/> says <c>enforce</c>.</summary>
    public static bool FloorEnforced(string? value) => string.Equals(value?.Trim(), "enforce", StringComparison.OrdinalIgnoreCase);

    /// <summary>What applies when an application sets nothing: nobody is made to, every method is accepted.</summary>
    public static SecondStepPolicy Default { get; } = new(SecondStepRequirement.None, SecondStepMethods.All);

    /// <summary>Reads a policy from the two setting values. An unknown word in either is ignored; a methods
    /// value that names no known method means every method.</summary>
    public static SecondStepPolicy Parse(string? required, string? methods)
    {
        var requirement = (required ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "admins" => SecondStepRequirement.Admins,
            "all" => SecondStepRequirement.All,
            _ => SecondStepRequirement.None,
        };

        var accepted = new List<string>();
        var named = (methods ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var known in SecondStepMethods.All)
            foreach (var name in named)
                if (string.Equals(name, known, StringComparison.OrdinalIgnoreCase) && !accepted.Contains(known))
                    accepted.Add(known);
        return new SecondStepPolicy(requirement, accepted.Count == 0 ? SecondStepMethods.All : accepted);
    }

    /// <summary>
    /// What this policy means for one person: whether a second step is required of them and which methods
    /// they may answer with — the application's choice with the installation's floor applied on top.
    /// </summary>
    /// <param name="isAdministrator">The person administers the installation or this application.</param>
    /// <param name="floorEnforced">The installation enforces the administrators' floor (<see cref="AdminFloorKey"/>).</param>
    public SecondStepDemand For(bool isAdministrator, bool floorEnforced)
    {
        var required = Required == SecondStepRequirement.All
                    || (isAdministrator && (floorEnforced || Required == SecondStepRequirement.Admins));

        var accepted = new List<string>();
        foreach (var method in SecondStepMethods.All)
        {
            var listed = false;
            foreach (var m in Methods) if (m == method) listed = true;
            if (isAdministrator)
            {
                // The floor: never an e-mail code; an authenticator app and a recovery code always.
                if (method == SecondStepMethods.Email) continue;
                if (method is SecondStepMethods.Totp or SecondStepMethods.Recovery) listed = true;
            }
            if (listed) accepted.Add(method);
        }
        return new SecondStepDemand(required, accepted);
    }
}

/// <summary>What a policy asks of one person.</summary>
/// <param name="Required">A second step is required of this person here.</param>
/// <param name="AcceptedMethods">The methods this person may answer with here, strongest first.</param>
public sealed record SecondStepDemand(bool Required, IReadOnlyList<string> AcceptedMethods)
{
    /// <summary>True when <paramref name="method"/> is accepted from this person.</summary>
    public bool Accepts(string method)
    {
        foreach (var m in AcceptedMethods) if (m == method) return true;
        return false;
    }
}
