using System.ComponentModel.DataAnnotations;

namespace Foundation.Web;

public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    /// <summary>
    /// Origens do front autorizadas a ler respostas e a fazer requisições que alteram dados (CORS e
    /// proteção contra CSRF). Ex.: <c>https://app.suaempresa.com</c>. A própria origem da API é sempre aceita.
    /// </summary>
    [Required]
    public IReadOnlyList<string> AllowedOrigins { get; init; } = [];

    /// <summary>IPs dos proxies reversos confiáveis (além de localhost), para ler X-Forwarded-For.</summary>
    [Required]
    public IReadOnlyList<string> TrustedProxies { get; init; } = [];

    /// <summary>Redes (CIDR) de proxies confiáveis, ex.: a rede interna dos containers.</summary>
    [Required]
    public IReadOnlyList<string> TrustedNetworks { get; init; } = [];

    /// <summary>Quantos proxies existem entre o cliente e a API (ex.: CDN + servidor web = 2).</summary>
    [Range(1, 10)]
    public int ForwardLimit { get; init; } = 1;
}

/// <summary>
/// Os limites que todo app tem. O app que precisa de outros lê a mesma seção numa classe dele e
/// acrescenta as políticas (ver <see cref="RateLimitPartitions"/>).
/// </summary>
public sealed class RateLimitOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>Limite geral, por usuário autenticado ou por IP.</summary>
    [Range(1, 1_000_000)]
    public int GlobalPermitsPerMinute { get; init; } = 300;

    /// <summary>Limite das rotas de login e cadastro (<see cref="RateLimitPolicies.Auth"/>), por IP. Baixo de propósito (força bruta).</summary>
    [Range(1, 1_000_000)]
    public int AuthPermitsPerMinute { get; init; } = 10;

    /// <summary>
    /// Limite da empresa inteira, somando todas as pessoas e agentes dela, além do de cada um: uma empresa
    /// (ou uma integração dela em laço) não toma a API das outras.
    /// </summary>
    [Range(1, 10_000_000)]
    public int TenantPermitsPerMinute { get; init; } = 1200;
}

/// <summary>Contagem de consultas ao banco por requisição (o sinal do N+1).</summary>
public sealed class DatabaseQueriesOptions
{
    public const string SectionName = "DatabaseQueries";

    /// <summary>Requisição com mais consultas que isto vira aviso no log, com a rota.</summary>
    [Range(1, 100_000)]
    public int WarnAbove { get; init; } = 30;

    /// <summary>
    /// Devolve <c>Server-Timing: db;desc="N";dur=ms</c> em cada resposta (aparece no DevTools e as provas do
    /// app conferem por ele). Ligue em desenvolvimento e nas provas; fora, revela o tamanho das consultas.
    /// </summary>
    public bool ServerTiming { get; init; }
}
