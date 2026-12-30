namespace Foundation.Identity;

/// <summary>
/// As identidades que não são pessoas, como o cérebro: precisam de um usuário e de um vínculo com a
/// empresa para entrar no <c>/mcp</c>, mas não são da equipe. Ficam fora das listas de pessoas (quem é
/// da equipe, para escolher um responsável ou mencionar, e a tela da equipe). Cada pacote que cria uma
/// identidade assim registra o <c>sub</c> dela aqui.
/// </summary>
public sealed class ServiceIdentityOptions
{
    /// <summary>Os <c>sub</c> das identidades externas que não são pessoas.</summary>
    public ISet<string> Subjects { get; } = new HashSet<string>(StringComparer.Ordinal);
}

internal static class ServiceIdentityQueries
{
    /// <summary>Só as pessoas: tira os usuários vinculados a uma identidade de serviço.</summary>
    public static IQueryable<User> People(this IQueryable<User> users, ServiceIdentityOptions options)
    {
        if (options.Subjects.Count == 0)
        {
            return users;
        }

        var subjects = options.Subjects.ToList();
        return users.Where(user => !user.ExternalIdentities.Any(identity => subjects.Contains(identity.Subject)));
    }
}
