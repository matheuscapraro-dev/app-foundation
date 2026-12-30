using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Foundation.Application;
using Foundation.Domain;
using Foundation.Identity;

namespace Foundation.Help;

/// <summary>
/// O que a ajuda do app lembra de uma pessoa nesta empresa: se ela fechou o cartão de primeiros passos e
/// a última novidade que viu. Fica no servidor para valer no celular e no computador. Quem nunca mexeu
/// não tem registro (<see cref="Default"/>); o registro nasce na primeira mudança.
/// </summary>
[NotAudited]
public sealed class HelpState : Entity, ITenantOwned
{
    private HelpState()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>Quando a pessoa fechou o cartão de primeiros passos (ele não volta).</summary>
    public DateTimeOffset? SetupCardDismissedAt { get; private set; }

    /// <summary>O dia da última novidade que a pessoa viu na ajuda.</summary>
    public DateOnly? LastSeenNews { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static HelpState Default(Guid userId) => new() { UserId = userId };

    public void DismissSetupCard(DateTimeOffset now)
    {
        SetupCardDismissedAt ??= now;
        UpdatedAt = now;
    }

    /// <summary>Viu as novidades até este dia. Nunca volta para trás (outro aparelho mais antigo não desfaz).</summary>
    public void SeeNews(DateOnly day, DateTimeOffset now)
    {
        if (LastSeenNews is null || day > LastSeenNews)
        {
            LastSeenNews = day;
        }

        UpdatedAt = now;
    }
}

/// <summary>De quem é o passo: da empresa (feito uma vez, por quem administra) ou de cada pessoa.</summary>
public enum SetupScope
{
    Company = 0,
    Personal = 1,
}

/// <summary>
/// Um passo de "primeiros passos": o que falta para usar o app inteiro. Pronto ou não sai dos dados de
/// verdade (há canal conectado? a pessoa criou o primeiro registro?), nunca de um clique na ajuda, então
/// o passo feito por outro caminho também conta. Cada passo é uma classe do app, registrada com
/// <see cref="HelpDependencyInjection.AddSetupStep{TStep}"/> na ordem em que aparece.
/// </summary>
public interface ISetupStep
{
    /// <summary>Estável: o front e as provas falam dele por este id.</summary>
    string Id { get; }

    SetupScope Scope { get; }

    string Title { get; }

    string Description { get; }

    /// <summary>A tela onde se faz o passo (com a busca, se precisar).</summary>
    string Href { get; }

    /// <summary>Quem pode fazer; quem não pode vê o passo da empresa (sem o botão) e não vê o pessoal. Nulo: todos.</summary>
    string? Permission { get; }

    /// <summary>Se o passo vale neste ambiente (um canal que só existe configurado, por exemplo).</summary>
    bool IsAvailable => true;

    Task<bool> IsDoneAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>O contexto do app implementa (tabela com <see cref="HelpModelBuilderExtensions.AddFoundationHelp"/>).</summary>
public interface IHelpDbContext
{
    DbSet<HelpState> HelpStates { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}

/// <param name="CanDo">Se quem pergunta pode fazer o passo; senão a tela diz que é de quem administra.</param>
public sealed record SetupStepResponse(string Id, SetupScope Scope, string Title, string Description, string Href, bool Done, bool CanDo);

/// <summary>Os passos da empresa e os de quem pergunta, e quantos já estão prontos.</summary>
public sealed record SetupProgressResponse(IReadOnlyList<SetupStepResponse> Steps, int Done, int Total);

/// <param name="SetupCardDismissed">Se a pessoa fechou o cartão de primeiros passos.</param>
/// <param name="LastSeenNews">O dia da última novidade da ajuda que ela viu.</param>
public sealed record HelpStateResponse(bool SetupCardDismissed, DateOnly? LastSeenNews);

/// <summary>Fecha o cartão e/ou registra a última novidade vista. Campo omitido fica como está; fechar não se desfaz.</summary>
public sealed record UpdateHelpState(bool? DismissSetupCard = null, DateOnly? LastSeenNews = null);

/// <summary>Os primeiros passos e o estado da ajuda de quem está logado.</summary>
public sealed class HelpBook(IHelpDbContext db, ICurrentActor actor, IEnumerable<ISetupStep> steps, TimeProvider timeProvider)
{
    /// <summary>
    /// Os passos da empresa (todos veem; só quem pode tem o botão) e os de quem pergunta (só os que ela
    /// pode fazer). <paramref name="hasPermission"/> diz se a sessão tem uma permissão.
    /// </summary>
    public async Task<SetupProgressResponse> SetupAsync(Func<string, bool> hasPermission, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hasPermission);
        var userId = actor.UserId ?? Guid.Empty;
        var result = new List<SetupStepResponse>();
        foreach (var step in steps.Where(candidate => candidate.IsAvailable))
        {
            var canDo = step.Permission is not { } permission || hasPermission(permission);
            if (step.Scope == SetupScope.Personal && !canDo)
            {
                continue;
            }

            // Um passo por vez: são poucos, e o DbContext não aceita consultas em paralelo.
            var done = await step.IsDoneAsync(userId, cancellationToken);
            result.Add(new SetupStepResponse(step.Id, step.Scope, step.Title, step.Description, step.Href, done, canDo));
        }

        return new SetupProgressResponse(result, result.Count(step => step.Done), result.Count);
    }

    public async Task<HelpStateResponse> GetStateAsync(CancellationToken cancellationToken)
    {
        var userId = actor.UserId ?? Guid.Empty;
        var state = await db.HelpStates.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.UserId == userId, cancellationToken)
            ?? HelpState.Default(userId);
        return ToResponse(state);
    }

    public async Task<Result<HelpStateResponse>> UpdateStateAsync(UpdateHelpState request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = timeProvider.GetUtcNow();

        // A novidade é de um dia que já passou (ou hoje, em qualquer fuso): um dia no futuro esconderia as próximas.
        if (request.LastSeenNews is { } seen && seen > DateOnly.FromDateTime(now.UtcDateTime.AddDays(1)))
        {
            return Error.Validation(new Dictionary<string, string[]> { ["lastSeenNews"] = ["O dia da novidade não pode estar no futuro."] });
        }

        var userId = actor.UserId ?? Guid.Empty;
        var state = await db.HelpStates.FirstOrDefaultAsync(candidate => candidate.UserId == userId, cancellationToken);
        if (state is null)
        {
            state = HelpState.Default(userId);
            db.HelpStates.Add(state);
        }

        if (request.DismissSetupCard == true)
        {
            state.DismissSetupCard(now);
        }

        if (request.LastSeenNews is { } day)
        {
            state.SeeNews(day, now);
        }

        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(state);
    }

    private static HelpStateResponse ToResponse(HelpState state) => new(state.SetupCardDismissedAt is not null, state.LastSeenNews);
}

public static class HelpModelBuilderExtensions
{
    /// <summary>A tabela <c>help_states</c> no modelo do app (uma linha por pessoa em cada empresa). A migration é gerada no app.</summary>
    public static ModelBuilder AddFoundationHelp<TTenant>(this ModelBuilder modelBuilder)
        where TTenant : TenantBase
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<HelpState>(builder =>
        {
            builder.ToTable("help_states");
            builder.HasOne<TTenant>().WithMany().HasForeignKey(state => state.TenantId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne<User>().WithMany().HasForeignKey(state => state.UserId).OnDelete(DeleteBehavior.Cascade);
            builder.HasIndex(state => new { state.TenantId, state.UserId }).IsUnique();
        });
        return modelBuilder;
    }
}

public static class HelpDependencyInjection
{
    /// <summary>O estado da ajuda e os primeiros passos (<see cref="HelpBook"/>). O contexto do app implementa <see cref="IHelpDbContext"/>.</summary>
    public static IServiceCollection AddFoundationHelp<TContext>(this IServiceCollection services)
        where TContext : DbContext, IHelpDbContext
    {
        services.TryAddScoped<IHelpDbContext>(provider => provider.GetRequiredService<TContext>());
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<HelpBook>();
        return services;
    }

    /// <summary>Um passo de primeiros passos, na ordem em que aparece.</summary>
    public static IServiceCollection AddSetupStep<TStep>(this IServiceCollection services)
        where TStep : class, ISetupStep
    {
        services.AddScoped<ISetupStep, TStep>();
        return services;
    }
}
