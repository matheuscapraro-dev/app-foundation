namespace Foundation.Identity;

/// <summary>E-mail como chave de conta: sem espaços nas pontas e em minúsculas.</summary>
public static class EmailAddresses
{
    public static string Normalize(string email)
    {
        ArgumentNullException.ThrowIfNull(email);
        return email.Trim().ToLowerInvariant();
    }
}
