namespace Foundation.Identity;

/// <summary>Papel do usuário dentro da empresa. Persistido como texto; não renomear os membros.</summary>
public enum Role
{
    Owner = 1,
    Admin = 2,
    Manager = 3,
    Agent = 4,
}
