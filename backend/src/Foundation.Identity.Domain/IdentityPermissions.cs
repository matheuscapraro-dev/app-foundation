namespace Foundation.Identity;

/// <summary>
/// As permissões que a própria identidade exige. O app as inclui no mapa de cada papel
/// (<c>IRolePermissions</c>) com o mesmo texto.
/// </summary>
public static class IdentityPermissions
{
    /// <summary>Ver a equipe com os papéis, convidar, mudar papel e tirar alguém da empresa.</summary>
    public const string ManageMembers = "users:manage";
}
