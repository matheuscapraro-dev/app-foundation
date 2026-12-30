using Microsoft.EntityFrameworkCore;
using Foundation.Application;

namespace Foundation.Identity;

/// <summary>
/// O que a identidade lê e grava no banco do app. O contexto do app implementa (as tabelas entram no
/// modelo com <see cref="IdentityModelBuilderExtensions.AddFoundationIdentity"/>). Vínculos e convites
/// são <c>ITenantOwned</c> e vêm filtrados pela empresa da requisição; conta, sessão e trilha são da
/// pessoa e não têm filtro.
/// </summary>
public interface IIdentityDbContext
{
    /// <summary>As empresas do app, só para ler o nome (criar é com o <see cref="ITenantProvisioner"/>).</summary>
    IQueryable<TenantBase> Tenants { get; }

    DbSet<User> Users { get; }

    DbSet<Session> Sessions { get; }

    DbSet<Membership> Memberships { get; }

    DbSet<Invitation> Invitations { get; }

    DbSet<SecurityEvent> SecurityEvents { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Quem está logado, com o que a sessão diz sobre ele. A camada web do app implementa.</summary>
public interface ISessionUser : IUserContext
{
    Guid? SessionId { get; }

    Role? Role { get; }

    /// <summary>Quando a pessoa provou quem é nesta sessão (para exigir login recente).</summary>
    DateTimeOffset? AuthenticatedAt { get; }
}

/// <summary>
/// O que cada papel pode fazer no app. Os papéis são da plataforma (dono, administrador, gestor,
/// atendente); as permissões, do app. Endpoint exige permissão, nunca papel.
/// </summary>
public interface IRolePermissions
{
    IReadOnlySet<string> For(Role role);
}

/// <summary>Como uma empresa nasce no app: a empresa e o que ela já precisa ter (funis, listas, configurações).</summary>
public interface ITenantProvisioner
{
    /// <summary>Cria a empresa e o que vem com ela, só adicionando ao contexto; quem chama grava.</summary>
    TenantBase Provision(string name);
}

/// <summary>
/// O que o app faz quando alguém sai da empresa (ex.: desligar o que estava em nome da pessoa). Roda
/// dentro da remoção, já com a empresa da requisição, antes da gravação: o que o gancho alterar no
/// contexto é gravado junto com a saída. Pode haver vários; nenhum é obrigatório.
/// </summary>
public interface IMemberRemovalHook
{
    Task OnRemovingAsync(Guid userId, Guid removedBy, CancellationToken cancellationToken);
}

/// <summary>Os dados do e-mail de convite. O link de aceite é do app (ex.: <c>/invite#token</c>).</summary>
public sealed record InvitationEmail(string To, string InviterName, string CompanyName, string Token);

/// <summary>Manda o e-mail de convite, com a marca e o endereço do app.</summary>
public interface IInvitationMailer
{
    Task SendAsync(InvitationEmail invitation, CancellationToken cancellationToken);
}

/// <summary>
/// O registro, no provedor de identidade do ecossistema, de quem usa este app: a página inicial do
/// ecossistema mostra o app só para quem está nele. O papel detalhado continua no app; aqui é só
/// "usa ou não usa".
/// </summary>
public interface IAppAccessDirectory
{
    /// <summary>Dá ou tira o acesso da pessoa, pelo <c>sub</c> dela no provedor. Repetir não faz mal.</summary>
    Task SetAccessAsync(string subject, bool hasAccess, CancellationToken cancellationToken);
}

/// <summary>Um app do ecossistema que a pessoa pode abrir.</summary>
/// <param name="Id">O id do app no ecossistema (o mesmo do papel de acesso dele).</param>
/// <param name="Url">O endereço em que o app abre.</param>
/// <param name="Group"><see cref="AppsGroup"/> para os apps; o que é de quem cuida da plataforma vem em outro grupo.</param>
/// <param name="Current">É o app que respondeu.</param>
public sealed record EcosystemApp(string Id, string Name, string Description, string Url, string Group, bool Current)
{
    public const string AppsGroup = "apps";
}

/// <summary>
/// Os apps do ecossistema que uma pessoa pode abrir, para o menu de troca de app. A lista e quem vê
/// cada um são do provedor de identidade; aqui é só leitura. Sem provedor configurado, a lista é vazia.
/// </summary>
public interface IEcosystemApps
{
    /// <summary>Os apps da pessoa, pelo <c>sub</c> dela no provedor. Falha do provedor vira lista vazia.</summary>
    Task<IReadOnlyList<EcosystemApp>> ListForAsync(string subject, CancellationToken cancellationToken);
}

/// <summary>
/// A posição do stream de eventos da empresa (tempo real), que o "quem sou eu" leva para a tela abrir
/// o stream antes de carregar dados. App sem stream fica com a padrão, que responde zero.
/// </summary>
public interface IRealtimeCursor
{
    Task<long> GetLastSeqAsync(Guid tenantId, CancellationToken cancellationToken);
}

internal sealed class NoRealtimeCursor : IRealtimeCursor
{
    public Task<long> GetLastSeqAsync(Guid tenantId, CancellationToken cancellationToken) => Task.FromResult(0L);
}

internal sealed class NoAppAccessDirectory : IAppAccessDirectory
{
    public Task SetAccessAsync(string subject, bool hasAccess, CancellationToken cancellationToken) => Task.CompletedTask;
}

internal sealed class NoEcosystemApps : IEcosystemApps
{
    public Task<IReadOnlyList<EcosystemApp>> ListForAsync(string subject, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EcosystemApp>>([]);
}
