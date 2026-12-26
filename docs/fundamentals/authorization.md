# Authorization

**Packages:** `Asdamir.Core` (permission/policy constants), `Asdamir.Web` (route authorization, audit)

## Introduction

Authorization in Asdamir is **permission-based**: roles are granted permissions, policies map to those permissions, and endpoints/pages require a policy. The framework adds route-level authorization, an authorization cache and an authorization audit trail on top of ASP.NET Core's primitives.

## Registration

```csharp
builder.Services.AddBasicAuthorization();        // policy + permission plumbing
// or, with the enterprise add-ons (cache, audit, rate-limited checks):
builder.Services.AddEnterpriseAuthorization();
```

## Permissions & policies

Permission and policy names are centralized as constants in `Asdamir.Core.Authorization`:

```csharp
using Asdamir.Core.Authorization;

[Authorize(Policy = PolicyNames.ProductsRead)]
public IActionResult List() => ...;
```

Define permissions once and reference them everywhere — this keeps endpoint guards, role definitions and the admin UI in sync.

### A policy per permission, without registering one (`perm:<code>`)

A signed-in user's token carries one `perm` claim per permission code their roles grant. To require one, name
it — on a controller, an action or a page:

```csharp
builder.Services.AddPermissionPolicies();          // Asdamir.Core 2.16.0+, once per host

[Authorize(Policy = "perm:orders.view")]           // or PermissionPolicy.For("orders.view")
public sealed class OrdersController : ControllerBase { … }
```

```razor
@attribute [Authorize(Policy = "perm:orders.view")]
```

`perm:<code>` means "signed in, and holds the permission `<code>`"; nothing is registered per permission. A
policy registered under that very name wins, and `perm:` with no code is an unknown policy (the request fails
loudly) — never a policy every signed-in user passes. `asdamir new feature` writes this on the page and on the
controller it generates, with the same code its menu entry is seeded with: **a menu entry that is not shown is
not a refusal** — a user who types the address, or calls the API, is refused by the policy.

## Route authorization (Blazor / middleware)

`Asdamir.Web.Security` provides route-level authorization so unauthenticated/unauthorized navigation is blocked before a page renders, plus components such as `AuthorizeView`, `AuthenticationGuard` and `AccessDenied`. Authorization decisions are cached (route-normalized — the query string is stripped so high-cardinality URLs don't explode the cache) and can be audited.

## Two-tier RBAC (AdminConsole)

The management application layers two independent RBAC scopes:

1. **Admin-pool RBAC** — gates which *managed apps* an operator may administer. SuperAdmins reach every app; everyone else reaches only the apps assigned to them. Being assigned to an app grants **read** access; changing its configuration, localization, roles, role assignments, outbox messages or jobs additionally requires the matching write permission.
2. **Managed-app RBAC** — each managed app defines its own roles, permissions and role assignments for its end users.

See [Architecture → Security & multi-tenancy](../ARCHITECTURE.md#security-multi-tenancy).

## One identity per person, access granted per app

A person has **one** user in an installation — one e-mail, one password, one second step — and is given access
to each app separately, with that app's own roles. The management console is one such app. Access to an app is
a **membership**: the roles the person holds there. This is the same whether they sign in with a password or
through single sign-on (the directory proves who the person is; the membership decides what they may enter).

| Rule | What it means |
|---|---|
| **No membership, no entry** | Sign-in to an app — password, second step, token renewal, password change and reset, single sign-on — succeeds only with an **active** membership of *that* app. A super admin, a console role or a role in another app gives nothing there. The console takes only a super admin or the holder of an active console role, and asks again at every renewal. A refusal is the same answer as a wrong password; the audit trail records the real reason. |
| **One app's permissions per token** | A token carries the role and permission codes of the app it was issued for — the console's token the console's, an app's token that app's. What an operator may do in a managed app is asked per app. |
| **A console role covers the installation through one permission** | `console.allapps`: the pages a console role opens cover every app, also one registered later. Seeded on the read-only `Watcher` role. A console role without it stays narrowed to the apps its holder has a role on. Covering an app is reading the console's pages about it — not a membership of the app. |
| **An app's administrator manages membership, not the identity** | See below. |
| **A password an app's administrator chose opens that app only** | Whoever chose a password knows it. It works in the app whose administrator set it and nowhere else — not in another app, not in the console — until the person sets their own through a mailed link, or a platform administrator sets one. Changing it with the current password does not lift this. A person who is given access elsewhere meanwhile receives the link with that access. |
| **Whose lockout and password rules** | A person who belongs to one app alone keeps that app's rules. Anyone else — a member of several apps, a console operator — gets the installation's rules at every door. The failed-attempt count is one per person: a lock holds everywhere. |
| **Membership changes are their own audit kind** | `membership.grant`, `membership.roles`, `membership.revoke`, `membership.active`, `membership.remove`: who, whom, which app, the roles before and after. A super admin who gives themselves access to an app is recorded like anyone else. |

### What an app's administrator can reach

| Action in the app's **Users** page | A person who belongs to this app alone | A person who also has access elsewhere |
|---|---|---|
| Add by e-mail, give and take this app's roles, make the membership passive / active, remove from the app | yes | yes — this app only |
| End sessions | every session | this app's sessions only |
| Change name or phone, set a password, send the reset mail, clear a lock | yes | refused (`identity.shared`): the person themselves or a platform administrator does it |

**Adding a person** is by their exact e-mail and at least one role. The answer is the same whether an account
was created or an existing person became a member, and it tells nothing about an existing person (name, other
apps, state); what the administrator typed as name, phone or first password is used only for a new account.
The person receives a mail either way; a new account without a first password also receives the link to set
one, and so does an existing person whose password another app's administrator chose (the administrator who
adds them is not told). Making a membership passive or removing it ends the person's sessions **in this app**; their access to
other apps is not touched.

The platform administrator (a super admin) works on identities in the console: create a person, see their
memberships per app, give or remove a membership in any app, make the identity passive — which ends every
session in every app and in the console at once — set a password, clear a lock.

A free-mode app is one app with its own users, so there is nothing to share. The first rule holds there too:
an account needs at least one active role to sign in — with a password, a code, single sign-on or a renewed
session — and an account whose last role was taken is refused with the ordinary "wrong e-mail or password".

## An app manages its own users and roles

Authority has two worlds, and they do not overlap. The management console is for the platform's super
admin and the operators that person appoints. **An app's administrator is fully authorized inside that app and
has nothing in the console**: every app generated by Tools from this release on has its own **Users** page
(`/users`) and **Roles** page (`/roles`), in both modes.

| | Permission | What it opens |
|---|---|---|
| Users | `users.manage` | list, add a person by e-mail (with roles; an initial password is optional), give and take this app's roles, make the membership passive / active, remove from the app, end sessions — and, for a person who belongs to this app alone, edit name and phone, set a temporary password, unlock |
| Roles | `roles.manage` | list, create, describe, make passive / active, delete, choose permissions from this app's own catalogue |

`new app` seeds both permissions, grants them to the starter role `Admin`, and seeds the two menu entries. A user
without the permission does not see the entry, is refused at the page's address, and gets `403` from the
Gateway (`gateway/users/*`, `gateway/roles/*`, guarded with `perm:users.manage` / `perm:roles.manage`).

**Rules that always hold** (the same in both modes — one implementation, `AppAdministrationRules` in
Asdamir.Core; each refusal is a `409` with a sentence in the user's language):

| Rule | Key |
|---|---|
| Nobody makes their own account passive | `appadmin.self_passive` |
| Nobody takes a management permission (`users.manage`, `roles.manage`) from themselves — by changing their own roles, or by changing, making passive or deleting a role they hold | `appadmin.self_demotion` |
| The app always keeps at least one **active** user who holds **both** management permissions through active roles | `appadmin.last_admin` |
| The role `Admin` cannot be deleted or made passive | `appadmin.admin_role_protected` |
| The role `Admin` cannot lose a permission (it may gain one), those a [separation rule](#separation-of-duties) names included | `appadmin.admin_role_full` |
| A role somebody still holds is not deleted — take it from its holders first, or make it passive | `appadmin.role_in_use` |

`Admin` stays full as the app grows: the seeds `new feature` and `new page` write grant each new permission to
`Admin` by name. A **passive role** gives its holders nothing (no permission, no menu entry) until it is made
active again; a **passive user** cannot sign in, and their open sessions end at once.

**What a page can reach.** Only its own app. In a commercial app the app is taken from the caller's validated
token — never from the request — so a user id of another app or of the console answers `404`
(`user.not_found`), exactly like an id that does not exist. A person who also has access to another app or
to the console is listed (marked as external, without their phone number): this app manages its own
membership of them, and nothing about the account can be changed from here (`identity.shared` — see
[One identity per person](#one-identity-per-person-access-granted-per-app)). No answer of these endpoints
carries a password hash, a token or a reset link.

**Where it is stored and enforced.**

- **Commercial:** the page calls the app's Gateway, which checks the user's permission and hands the call on,
  under the user's own token, to the control plane (`api/admin/app-admin/users|roles`). The control plane
  checks the permission again from the database, applies the rules and writes the audit entry
  (`membership.*` for who has access with which roles, `appadmin.user.*` for the account, `appadmin.role.*`)
  under the acting user and the app; the Gateway records only what it
  refused itself.
- **Free:** the Gateway serves the pages from the app's own tables and writes the app's own audit trail
  (`users.*`, `roles.*`). Sessions an administrator ended are remembered in the Gateway's memory: after a
  restart an access token already issued lives until it expires (`Jwt:AccessTokenLifetimeMinutes`), while the
  refresh tokens stay revoked, so such a session cannot be renewed. A token issued in the same second a
  session was ended is refused as well — the user signs in again.

In both modes the rules are checked and then written in two steps; two administrators changing the last
administrator at the same instant are not serialized against each other.

> **Upgrade note (an app generated before this release).** See
> [`asdamir app doctor`](../cli.md#app-doctor-what-an-older-app-is-missing): it lists the files to copy from a
> freshly generated app. A commercial app additionally applies `seed_app_texts.sql` and
> `seed_app_administration.sql` of `db/admin-onboarding` to the vault, one file at a time (`db apply --file`); a free-mode app applies the new `…__freemode_app_administration.sql` migration to its own
> database.

## Separation of duties

Some permissions must not meet in one person: who proposes a payment never approves one. An app can declare
**separation rules**. A rule has a code and two sides, each a set of permission codes; one person may not hold a
permission from both. A rule is part of the app's design: a script of the app declares it, no page edits it,
and the app's Roles page shows it. An app that declares none behaves as if the feature were not there.

```sql
-- free mode: a migration of the app, on its own database
EXEC dbo.SeparationRule_Declare @code = N'maker-checker', @description = N'Who proposes never approves',
     @sideAJson = N'["order.propose"]', @sideBJson = N'["order.approve"]';

-- commercial: a script under db/admin-onboarding, on the vault; @appId is the app's
DECLARE @appId UNIQUEIDENTIFIER = (SELECT AppId FROM dbo.Apps WHERE Code = N'Shop');
EXEC dbo.SeparationRule_Declare @appId = @appId, @code = N'maker-checker', @description = N'Who proposes never approves',
     @sideAJson = N'["order.propose"]', @sideBJson = N'["order.approve"]';
```

On Oracle the procedure has the same name and arguments with the prefix `p_` (`p_code => N'maker-checker'`).
Seed the texts `Duty.<code>`, `Duty.<code>.A` and `Duty.<code>.B` in the app's languages: they are the rule's and
the sides' names on the page and in a refusal (without them the description and the codes are shown).
Declaring again with other sides replaces the rule; `SeparationRule_Remove` ends it.

**Where it is decided.** In the database, in the transaction of the change itself, so every way to end up with
both sides meets the same rule: giving a role, changing a role's permissions while somebody holds it together with
another, a role that would hold both sides on its own, making a passive role or a passive membership active, the
console's screens, a seed or registration script, a statement typed by hand. Changes that could collide are
put one after the other, so two at the same instant cannot slip through. The refusal is a `409`
(`separation.conflict`) that names the rule, both sides and the permissions that collide, in the user's language;
it is in the audit trail as a failure.

**The rules do not apply to `Admin`.** The app's `Admin` can do everything in the app: the role holds every permission,
those a rule names included, and a person who holds it may hold any other role beside it. Neither is refused or
listed. That needs the role `Admin` to be active and actively held **in this app**; `Admin` of another app is an
ordinary user here. So `Admin` is not a role to hand to somebody who works as maker or checker. Taking `Admin` away
is never refused by a rule; if the roles the person keeps break one, the Roles page lists it from then on.

**What already breaks a rule when it is declared stays.** Nothing is taken away silently: the declaring script
prints each violation, the Roles page lists it, and no new one is accepted. Taking a permission or a role away is
always possible, and so is a change that does not add to the conflict.

**What the rule cannot see**

- **One human with two accounts.** The rule compares accounts. Whether two accounts are one person is decided when
  people are added, not here.
- **An administrator who acts as somebody else.** Whoever holds `users.manage` can set a temporary password for a
  person whose account belongs to this app and sign in as them. The trail has the entry
  (`appadmin.user.password`; free mode `users.password`) with the administrator's name, but the sign-in that
  follows is recorded under the other person's. The person is **not** made to change that password at the next
  sign-in. Where it matters, send the reset mail instead of setting a password, require a
  [second sign-in step](authentication.md), and read those entries.
- **One duty after the other.** Taking the maker's role from a person and giving them the checker's is allowed; both
  steps are in the trail. A check that the approver of one record is not its proposer is still the app's own.

## Nobody gives more than they hold

Inside an app, `users.manage` and `roles.manage` open the pages; they do not make their holder an administrator:

| Change | Allowed when | Otherwise |
|---|---|---|
| give a role · create a role or add a permission to one · make a passive role active | the caller holds every permission it gives | `403` `authority.grant` |
| take a role from a person · take a permission from a role, make it passive, delete it · name, phone, password, unlock, second step, end sessions, passive, active, remove from the app | nobody it touches holds a permission in the app that the caller does not | `403` `authority.target` |

The sentence names the permissions the caller is missing, and the refused attempt is in the audit trail. The pages show
the same beforehand: the reason is on the person's row and beside the role, and what would be refused cannot be
clicked.

- **What the caller holds** is read from the database inside the change's own transaction — active roles of an active
  membership — not from their token. A passive role gives the caller nothing; the other person's passive roles do
  count, because an activation would bring them back.
- **Oneself is never "somebody who holds more"**: people may change their own account and end their own sessions. Nobody can
  give *themselves* more either.
- **The role `Admin` counts as holding every permission of the app**, also one that was never granted to it.
  Every other role gives what it holds, whatever it is called: managing users and roles is not enough to hand out a duty.
- **The console:** a super admin is not limited. Any other operator acts in an app with the rights they have through a
  role **in that app**. An operator who holds the console's Users page and no role in the app that covers its roles can
  look, and cannot give them: administering an app is done in the app, or by the super admin.
- Ending somebody's sessions, resetting their second step and sending a reset mail through the control plane are asked
  immediately before the change, not in one transaction with it.

## Authorization audit

Authorization decisions (grants and denials) can be written to the audit trail for security review — see [Audit Logging](audit-logging.md).

## See also

- [Authentication](authentication.md) · [Web Security](../web-security.md) · [Audit Logging](audit-logging.md)
