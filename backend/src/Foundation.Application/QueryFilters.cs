namespace Foundation.Application;

/// <summary>
/// Nomes dos filtros de consulta que a persistência aplica. Desligar um é decisão explícita do caso de
/// uso (<c>IgnoreQueryFilters(QueryFilters.TenantOnly)</c>), nunca padrão.
/// </summary>
public static class QueryFilters
{
    /// <summary>Só os registros da empresa do escopo (<see cref="ITenantContext"/>).</summary>
    public const string Tenant = "tenant";

    public static readonly IReadOnlyCollection<string> TenantOnly = [Tenant];

    /// <summary>Só os registros que não foram excluídos (<c>ISoftDeletable</c>).</summary>
    public const string Deleted = "deleted";

    /// <summary>
    /// Para ver também os excluídos, ainda dentro da empresa do escopo: a tela de excluídos, o restaurar e
    /// a conferência de valor único (<c>IgnoreQueryFilters(QueryFilters.DeletedOnly)</c>).
    /// </summary>
    public static readonly IReadOnlyCollection<string> DeletedOnly = [Deleted];
}
