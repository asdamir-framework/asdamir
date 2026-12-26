using System.Text.RegularExpressions;

namespace Asdamir.Core.Administration;

/// <summary>
/// A rule an app declares about its permissions: one person may not hold a permission of both sides.
/// </summary>
/// <param name="Code">The rule's code, unique in the app (letters, digits, dot, dash, underscore).</param>
/// <param name="Description">What the rule is for, in one sentence.</param>
/// <param name="SideA">The permission codes of the first side.</param>
/// <param name="SideB">The permission codes of the second side.</param>
public sealed record SeparationRule(string Code, string Description, IReadOnlyCollection<string> SideA, IReadOnlyCollection<string> SideB);

/// <summary>Two permissions one person (or one role) would hold although a rule keeps them apart.</summary>
/// <param name="RuleCode">The rule's code.</param>
/// <param name="AppId">The app, when the refusal named one (a free-mode app has only itself).</param>
/// <param name="HolderKind"><c>user</c> or <c>role</c>.</param>
/// <param name="Holder">The user's id, or the role's name.</param>
/// <param name="GivenPermission">The permission the change would give.</param>
/// <param name="GivenRole">The role it comes through.</param>
/// <param name="HeldPermission">The permission of the other side.</param>
/// <param name="HeldRole">The role that one comes through.</param>
public sealed record SeparationConflict(string RuleCode, Guid? AppId, string HolderKind, string Holder,
    string GivenPermission, string GivenRole, string HeldPermission, string HeldRole);

/// <summary>
/// Separation of duties: what an app's rules mean, in one place for the control plane, a free-mode app's
/// Gateway and the tests. The DATABASE decides a change (in the write's own transaction, so two simultaneous
/// requests cannot slip past each other); this class reads its refusal and answers the questions that need no
/// transaction.
/// <para>A person holds a permission through an active assignment of an active role. A person's account state
/// is not asked: a passive account is switched back on without anybody looking at its roles.</para>
/// <para><b>The rules do not apply to the app's administrator:</b> the role
/// <see cref="AppAdministrationRules.AdminRole"/> and whoever holds it (an active assignment of the active role, in
/// that app) do everything in the app. They keep everybody else's duties apart.</para>
/// </summary>
public static partial class SeparationOfDuties
{
    /// <summary>The stable key of the refusal; its text is <c>error.separation.conflict</c>.</summary>
    public const string ConflictKey = "separation.conflict";

    /// <summary>The number the database refuses a conflicting change with (SQL Server 50303, Oracle ORA-20303).</summary>
    public const int ConflictNumber = 50303;

    [GeneratedRegex(@"separation\.conflict \[(?<rule>[^\]]+)\](?: app (?<app>[0-9A-Fa-f-]{32,36}))?: (?<kind>user|role) (?<who>.+?) would hold (?<given>.+?) \((?<givenRole>[^)]*)\) and (?<held>.+?) \((?<heldRole>[^)]*)\)", RegexOptions.CultureInvariant)]
    private static partial Regex Refusal();

    /// <summary>Reads the database's refusal; null when the message is about something else.</summary>
    /// <param name="message">The message of the database error (either product's form of it).</param>
    public static SeparationConflict? Parse(string? message)
    {
        if (string.IsNullOrEmpty(message)) return null;
        var m = Refusal().Match(message);
        if (!m.Success) return null;
        Guid? app = Guid.TryParse(m.Groups["app"].Value, out var id) ? id : null;
        return new SeparationConflict(m.Groups["rule"].Value, app, m.Groups["kind"].Value, m.Groups["who"].Value,
            m.Groups["given"].Value, m.Groups["givenRole"].Value, m.Groups["held"].Value, m.Groups["heldRole"].Value);
    }

    /// <summary>The text of a refusal, in the form <see cref="Parse"/> reads and the database writes.</summary>
    /// <param name="conflict">The conflict.</param>
    public static string Describe(SeparationConflict conflict)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        var app = conflict.AppId is { } id ? $" app {id}" : "";
        return $"{ConflictKey} [{conflict.RuleCode}]{app}: {conflict.HolderKind} {conflict.Holder} would hold "
             + $"{conflict.GivenPermission} ({conflict.GivenRole}) and {conflict.HeldPermission} ({conflict.HeldRole})";
    }

    /// <summary>
    /// The first conflict among <paramref name="roles"/> held together by one person — or null. Passive roles
    /// give nothing and are left out. Only a conflict that one of the permissions in <paramref name="given"/>
    /// takes part in is reported: a change that gives nothing of a rule is not refused for what was there before.
    /// Null whenever an active Admin role is among them.
    /// </summary>
    /// <param name="rules">The app's rules.</param>
    /// <param name="roles">The roles the person holds after the change.</param>
    /// <param name="given">The role code and permission of every permission the change gives; null = all of them.</param>
    /// <param name="holderKind"><c>user</c> or <c>role</c>, for the answer.</param>
    /// <param name="holder">Who, for the answer.</param>
    public static SeparationConflict? FindConflict(IReadOnlyCollection<SeparationRule> rules, IReadOnlyCollection<AppAdminRole> roles,
        IReadOnlyCollection<(string Role, string Permission)>? given, string holderKind, string holder)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(roles);
        foreach (var role in roles) if (role.IsActive && Same(role.Code, AppAdministrationRules.AdminRole)) return null;
        foreach (var rule in rules)
            foreach (var role in roles)
            {
                if (!role.IsActive) continue;
                foreach (var permission in role.Permissions)
                {
                    if (given is not null && !Given(given, role.Code, permission)) continue;
                    var other = Holds(rule.SideA, permission) ? rule.SideB : Holds(rule.SideB, permission) ? rule.SideA : null;
                    if (other is null) continue;
                    foreach (var second in roles)
                    {
                        if (!second.IsActive) continue;
                        foreach (var held in second.Permissions)
                            if (Holds(other, held))
                                return new SeparationConflict(rule.Code, null, holderKind, holder, permission, role.Code, held, second.Code);
                    }
                }
            }
        return null;
    }

    /// <summary>
    /// The roles in the order to give them one by one: <see cref="AppAdministrationRules.AdminRole"/> first,
    /// because from then on no rule applies to the person.
    /// </summary>
    /// <param name="roleCodes">The roles to give.</param>
    public static IReadOnlyList<string> InGivingOrder(IReadOnlyCollection<string> roleCodes)
    {
        ArgumentNullException.ThrowIfNull(roleCodes);
        var ordered = new List<string>(roleCodes.Count);
        foreach (var code in roleCodes) if (Same(code, AppAdministrationRules.AdminRole)) ordered.Add(code);
        foreach (var code in roleCodes) if (!Same(code, AppAdministrationRules.AdminRole)) ordered.Add(code);
        return ordered;
    }

    private static bool Given(IReadOnlyCollection<(string Role, string Permission)> given, string role, string permission)
    {
        foreach (var (r, p) in given) if (Same(r, role) && Same(p, permission)) return true;
        return false;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool Holds(IReadOnlyCollection<string> codes, string code)
    {
        foreach (var held in codes) if (Same(held, code)) return true;
        return false;
    }
}
