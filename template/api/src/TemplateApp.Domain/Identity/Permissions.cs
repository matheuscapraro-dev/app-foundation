using System.Collections.Frozen;
using Foundation.Identity;

namespace TemplateApp.Domain.Identity;

/// <summary>
/// Permissões granulares. Endpoints exigem permissões, nunca papéis diretamente; assim dá para
/// criar papéis personalizados depois sem tocar nos endpoints. Permissão nova entra aqui, no papel
/// que a recebe e em <c>web/src/features/session/model.ts</c>.
/// </summary>
public static class Permissions
{
    /// <summary>Usar o app: entrar, ver a equipe e as telas comuns.</summary>
    public const string AppUse = "app:use";

    public const string UsersManage = IdentityPermissions.ManageMembers;

    public const string SettingsManage = "settings:manage";

    /// <summary>Ver a auditoria: quem mudou, quando e o quê, com os valores de antes.</summary>
    public const string AuditRead = "audit:read";

    private static readonly FrozenSet<string> AgentPermissions = FrozenSet.ToFrozenSet([AppUse]);

    private static readonly FrozenSet<string> ManagerPermissions = FrozenSet.ToFrozenSet([.. AgentPermissions, AuditRead]);

    private static readonly FrozenSet<string> AdminPermissions =
        FrozenSet.ToFrozenSet([.. ManagerPermissions, UsersManage, SettingsManage]);

    public static IReadOnlySet<string> For(Role role) => role switch
    {
        Role.Owner or Role.Admin => AdminPermissions,
        Role.Manager => ManagerPermissions,
        Role.Agent => AgentPermissions,
        _ => FrozenSet<string>.Empty,
    };

    public static bool Has(Role role, string permission) => For(role).Contains(permission);
}
