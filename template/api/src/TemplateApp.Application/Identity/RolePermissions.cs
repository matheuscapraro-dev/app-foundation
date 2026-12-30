using TemplateApp.Domain.Identity;
using Foundation.Identity;

namespace TemplateApp.Application.Identity;

/// <summary>O que cada papel pode fazer no app (<see cref="Permissions"/>).</summary>
internal sealed class RolePermissions : IRolePermissions
{
    public IReadOnlySet<string> For(Role role) => Permissions.For(role);
}
