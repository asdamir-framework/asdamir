// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.Text.RegularExpressions;

namespace Asdamir.Core.Administration;

/// <summary>What a change of an app's people and roles does, as the authority question is asked about it.</summary>
public static class AuthorityAction
{
    /// <summary>Something done to a person: password, second step, details, state, lock, sessions, removal, a role taken.</summary>
    public const string Person = "person";
    /// <summary>Roles given to a person, besides the ones they have.</summary>
    public const string RolesAdd = "roles.add";
    /// <summary>A person gets exactly the roles named: the new ones are given, the others are taken.</summary>
    public const string RolesSet = "roles.set";
    /// <summary>A role gets exactly the permissions named (no role = a role about to be created).</summary>
    public const string RolePermissions = "role.permissions";
    /// <summary>A role is made active: everything it grants is given to its holders.</summary>
    public const string RoleActivate = "role.activate";
    /// <summary>A role is made passive or deleted: everything it grants is taken from its holders.</summary>
    public const string RoleTake = "role.take";
}

/// <summary>A refusal of <see cref="Authority"/>, read from the database's message.</summary>
/// <param name="IsTarget">True: the person (or a holder of the role) holds more than the caller; false: the caller would give more than they hold.</param>
/// <param name="Missing">The permissions the caller does not hold, as one readable list.</param>
public sealed record AuthorityRefusal(bool IsTarget, string Missing);

/// <summary>One line of <c>dbo.Authority_ListReach</c>: something the caller cannot do, and one permission they lack for it.</summary>
public sealed class AuthorityReachRow
{
    /// <summary><c>person</c>, <c>role</c>, <c>holder</c> or <c>permission</c>.</summary>
    public string Kind { get; set; } = "";
    /// <summary>The person's number, the role's name or the permission's code.</summary>
    public string Item { get; set; } = "";
    /// <summary>A permission the caller does not hold.</summary>
    public string PermissionCode { get; set; } = "";
}

/// <summary>
/// What a page of people and roles shows as not possible, with the permissions the caller is missing for it. For
/// showing only: the change itself is decided again by the database.
/// </summary>
/// <param name="People">By a person's number: their account cannot be changed and no role taken from them.</param>
/// <param name="Roles">By a role's name: it cannot be given or made active.</param>
/// <param name="Holders">By a role's name: it cannot be made passive or deleted and loses no permission, because of who holds it.</param>
/// <param name="Permissions">The permissions that cannot be put into a role.</param>
public sealed record AuthorityReach(IReadOnlyDictionary<string, string> People, IReadOnlyDictionary<string, string> Roles,
    IReadOnlyDictionary<string, string> Holders, IReadOnlyCollection<string> Permissions)
{
    /// <summary>Nothing is out of reach.</summary>
    public static AuthorityReach None { get; } = From([]);

    /// <summary>The database's lines, gathered by what they are about.</summary>
    /// <param name="rows">The lines.</param>
    public static AuthorityReach From(IEnumerable<AuthorityReachRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var missing = new Dictionary<string, SortedDictionary<string, SortedSet<string>>>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (!missing.TryGetValue(row.Kind, out var items)) missing[row.Kind] = items = new(StringComparer.OrdinalIgnoreCase);
            if (!items.TryGetValue(row.Item, out var codes)) items[row.Item] = codes = new(StringComparer.OrdinalIgnoreCase);
            codes.Add(row.PermissionCode);
        }

        Dictionary<string, string> Of(string kind)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (missing.TryGetValue(kind, out var items))
                foreach (var (item, codes) in items) result[item] = Authority.List([.. codes]);
            return result;
        }

        return new AuthorityReach(Of("person"), Of("role"), Of("holder"), missing.TryGetValue("permission", out var all) ? [.. all.Keys] : []);
    }
}

/// <summary>
/// Nobody gives more than they hold, and nobody acts on the account of somebody who holds more — inside one app.
/// <para><b>What the caller holds:</b> the permissions of the active roles they have through active assignments.
/// Whoever holds the starter role <see cref="AppAdministrationRules.AdminRole"/> counts as holding EVERY
/// permission of the app, also one that was never granted to it.</para>
/// <para><b>What the other person holds:</b> every role they have, active or passive — a passive administrator's
/// password is not a limited administrator's to choose.</para>
/// <para>The DATABASE decides, in the write's own transaction and on the rights of that moment; this class names
/// the refusal and answers for the in-memory twins.</para>
/// </summary>
public static partial class Authority
{
    /// <summary>The key of "you cannot give more than you hold"; its text is <c>error.authority.grant</c>.</summary>
    public const string GrantKey = "authority.grant";
    /// <summary>The key of "this person holds more than you do"; its text is <c>error.authority.target</c>.</summary>
    public const string TargetKey = "authority.target";
    /// <summary>The number the database refuses a grant with (SQL Server 50306, Oracle ORA-20306).</summary>
    public const int GrantNumber = 50306;
    /// <summary>The number the database refuses an act on a person with (SQL Server 50307, Oracle ORA-20307).</summary>
    public const int TargetNumber = 50307;
    /// <summary>How many missing permissions a refusal names; the rest are counted.</summary>
    public const int Named = 8;

    [GeneratedRegex(@"authority\.(?<what>grant|target): (?<missing>[^\r\n]*)", RegexOptions.CultureInvariant)]
    private static partial Regex Refusal();

    /// <summary>Reads the database's refusal; null when the message is about something else.</summary>
    /// <param name="message">The message of the database error (either product's form of it).</param>
    public static AuthorityRefusal? Parse(string? message)
    {
        if (string.IsNullOrEmpty(message)) return null;
        var m = Refusal().Match(message);
        return m.Success ? new AuthorityRefusal(m.Groups["what"].Value == "target", m.Groups["missing"].Value.Trim()) : null;
    }

    /// <summary>The permissions of <paramref name="wanted"/> the caller does not hold, each once, in order.</summary>
    /// <param name="held">What the caller holds.</param>
    /// <param name="wanted">What would be given, or what the other person holds.</param>
    public static IReadOnlyList<string> Missing(IReadOnlyCollection<string> held, IEnumerable<string> wanted)
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(wanted);
        var mine = new HashSet<string>(held, StringComparer.OrdinalIgnoreCase);
        var missing = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var code in wanted) if (!mine.Contains(code)) missing.Add(code);
        return [.. missing];
    }

    /// <summary>The text of a refusal, in the form <see cref="Parse"/> reads and the database writes; null when nothing is missing.</summary>
    /// <param name="isTarget">True for an act on a person, false for a grant.</param>
    /// <param name="missing">The permissions the caller does not hold.</param>
    public static string? Describe(bool isTarget, IReadOnlyList<string> missing)
        => missing is { Count: > 0 } ? $"{(isTarget ? TargetKey : GrantKey)}: {List(missing)}" : null;

    /// <summary>A readable list: the first <see cref="Named"/> codes and how many more there are.</summary>
    /// <param name="codes">The permission codes.</param>
    public static string List(IReadOnlyList<string> codes)
    {
        ArgumentNullException.ThrowIfNull(codes);
        var named = string.Join(", ", codes.Take(Named));
        return codes.Count > Named ? $"{named} (+{codes.Count - Named})" : named;
    }
}
