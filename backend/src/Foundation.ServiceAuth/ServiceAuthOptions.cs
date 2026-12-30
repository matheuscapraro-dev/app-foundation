namespace Foundation.ServiceAuth;

public static class ServiceAuthDefaults
{
    /// <summary>O esquema das chamadas de outro app (token de máquina + pessoa nos cabeçalhos).</summary>
    public const string Scheme = "FoundationService";

    /// <summary>Escolhe pela rota: <see cref="PathPrefix"/> pelo token de serviço; o resto, pelo esquema de antes.</summary>
    public const string RouteScheme = "FoundationServiceRoute";

    /// <summary>Onde um app recebe as chamadas de outros apps.</summary>
    public const string PathPrefix = "/api/svc";

    /// <summary>
    /// Onde um app recebe as chamadas de outro app em nome da empresa, sem pessoa (o worker, por exemplo):
    /// só a organização no cabeçalho. A identidade tem a empresa e o app que chamou, nunca um usuário.
    /// </summary>
    public const string SystemPathPrefix = "/api/svc/system";

    /// <summary>O <c>sub</c> da pessoa no provedor de identidade, em nome de quem o outro app chama.</summary>
    public const string ActorHeader = "Foundation-Actor";

    /// <summary>A organização do provedor de identidade da empresa (a mesma em todos os apps).</summary>
    public const string OrganizationHeader = "Foundation-Organization";

    /// <summary>O app que chamou (o nome dado em <see cref="ServiceAuthOptions.Callers"/>).</summary>
    public const string CallerClaim = "foundation_caller";
}

/// <summary>
/// As chamadas entre apps (seção <c>ServiceAuth</c>). Quem recebe diz que audiências aceita e que apps
/// conhece; quem chama diz as credenciais da conta de máquina dele e onde mora cada app que ele chama.
/// </summary>
public sealed class ServiceAuthOptions
{
    public const string SectionName = "ServiceAuth";

    /// <summary>As audiências aceitas no token (o id do projeto no provedor de identidade). Sem nenhuma, ninguém entra.</summary>
    public string[] Audiences { get; init; } = [];

    /// <summary>
    /// Os apps que podem chamar este, pelo cliente do token (<c>client_id</c>): <c>svc-sample → sample</c>.
    /// Fora daqui, o token é recusado, mesmo válido (no Zitadel todo app do projeto tem a audiência dos outros).
    /// </summary>
    public Dictionary<string, string> Callers { get; init; } = [];

    /// <summary>A conta de máquina deste app no provedor de identidade, para chamar os outros.</summary>
    public ServiceClientCredentials? Client { get; init; }

    /// <summary>Os apps que este chama, pelo nome: <c>tasks → https://tasks…</c>.</summary>
    public Dictionary<string, ServiceEndpoint> Services { get; init; } = [];
}

public sealed class ServiceClientCredentials
{
    public string ClientId { get; init; } = string.Empty;

    public string ClientSecret { get; init; } = string.Empty;

    /// <summary>
    /// O que pedir no token. No Zitadel, a audiência do projeto vem pelo escopo
    /// <c>urn:zitadel:iam:org:project:id:&lt;projeto&gt;:aud</c>.
    /// </summary>
    public string Scope { get; init; } = "openid";
}

public sealed class ServiceEndpoint
{
    /// <summary>O endereço do app (a API dele), sem barra no fim.</summary>
    public string BaseUrl { get; init; } = string.Empty;

    /// <summary>Quanto esperar a resposta antes de desistir.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);
}
