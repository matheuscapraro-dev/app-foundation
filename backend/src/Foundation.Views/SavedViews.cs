using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Domain;
using Foundation.Identity;

namespace Foundation.Views;

/// <summary>
/// Uma visão salva de uma lista do app (<see cref="Board"/>): o filtro, a forma (quadro ou tabela), as
/// colunas e a ordem, com um nome. É da pessoa que criou ou da equipe toda. O conteúdo é o endereço da
/// tela (os parâmetros), que é do front: a API só guarda e devolve.
/// </summary>
public sealed class SavedView : AggregateRoot, ITenantOwned, IAuditable
{
    public const int MaxNameLength = 60;
    public const int MaxQueryLength = 2000;
    public const int MaxBoardLength = 40;

    private SavedView()
    {
    }

    public Guid TenantId { get; private set; }

    /// <summary>A lista do app onde a visão vale (gravado: o app não renomeia).</summary>
    public string Board { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    /// <summary>Os parâmetros da tela, como no endereço (sem o "?").</summary>
    public string Query { get; private set; } = null!;

    /// <summary>De quem é; nulo quando é da equipe (todos veem).</summary>
    public Guid? OwnerId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public bool IsShared => OwnerId is null;

    public static SavedView Create(string board, string name, string query, Guid? ownerId)
    {
        var view = new SavedView { Board = board, OwnerId = ownerId };
        view.Apply(name, query);
        return view;
    }

    public void Update(string name, string query) => Apply(name, query);

    /// <summary>Quem pode mexer: o dono, numa visão pessoal; quem cuida das da equipe, numa da equipe.</summary>
    public bool CanBeChangedBy(Guid? userId, bool canManageShared) => IsShared ? canManageShared : OwnerId == userId;

    private void Apply(string name, string query)
    {
        Name = name.Trim();
        Query = query.Trim().TrimStart('?');
    }
}

/// <summary>O contexto do app implementa (tabela com <see cref="ViewsModelBuilderExtensions.AddFoundationViews"/>).</summary>
public interface IViewsDbContext
{
    DbSet<SavedView> SavedViews { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed class ViewsOptions
{
    /// <summary>As listas do app que têm visões (<c>tasks</c>, <c>projects</c>). Gravadas: não renomear.</summary>
    public IList<string> Boards { get; } = [];

    /// <summary>Ver e guardar visões pessoais. Nulo: quem está logado na empresa.</summary>
    public string? UsePermission { get; set; }

    /// <summary>Criar, mudar e tirar as visões da equipe. Obrigatória.</summary>
    public string ManageSharedPermission { get; set; } = null!;
}

/// <param name="Query">Os parâmetros da tela, como no endereço (sem o "?").</param>
/// <param name="Shared">Da equipe (todos veem) ou só de quem criou.</param>
/// <param name="Mine">Quem vê criou (visão pessoal).</param>
public sealed record SavedViewResponse(Guid Id, string Board, string Name, string Query, bool Shared, bool Mine);

/// <param name="Shared">Da equipe; só quem cuida das visões da equipe pode.</param>
public sealed record SavedViewInput(string Board, string Name, string Query, bool Shared);

/// <summary>Renomear a visão ou guardar nela os filtros de agora.</summary>
public sealed record SavedViewUpdate(string Name, string Query);

public static class SavedViewErrors
{
    public static readonly Error NotFound = Error.NotFound("views.not_found", "Visão não encontrada.");

    public static readonly Error SharingNotAllowed = Error.Forbidden(
        "views.sharing_not_allowed",
        "Só quem cuida das visões da equipe cria ou muda uma visão da equipe.");

    internal static Error Field(string field, string message) =>
        Error.Validation(new Dictionary<string, string[]> { [field] = [message] });
}

/// <summary>
/// As visões de quem está logado: as da equipe e as dele. Quem pode cuidar das da equipe vem de quem chama
/// (a rota sabe a permissão da sessão); a visão pessoal de outra pessoa é como se não existisse.
/// </summary>
public sealed class SavedViewBook(IViewsDbContext db, ICurrentActor actor, IOptions<ViewsOptions> options)
{
    public async Task<Result<IReadOnlyList<SavedViewResponse>>> ListAsync(string board, CancellationToken cancellationToken)
    {
        if (!options.Value.Boards.Contains(board))
        {
            return SavedViewErrors.Field("board", "Esta lista não tem visões salvas.");
        }

        var userId = actor.UserId;
        var views = await db.SavedViews
            .AsNoTracking()
            .Where(view => view.Board == board && (view.OwnerId == null || view.OwnerId == userId))
            .OrderBy(view => view.OwnerId != null)
            .ThenBy(view => view.Name)
            .ToListAsync(cancellationToken);
        return views.Select(ToResponse).ToList();
    }

    public async Task<Result<SavedViewResponse>> CreateAsync(SavedViewInput input, bool canManageShared, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var invalid = Validate(input.Name, input.Query) ?? (options.Value.Boards.Contains(input.Board) ? null : SavedViewErrors.Field("board", "Esta lista não tem visões salvas."));
        if (invalid is not null)
        {
            return invalid;
        }

        if (input.Shared && !canManageShared)
        {
            return SavedViewErrors.SharingNotAllowed;
        }

        var view = SavedView.Create(input.Board, input.Name, input.Query, input.Shared ? null : actor.UserId);
        db.SavedViews.Add(view);
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(view);
    }

    public async Task<Result<SavedViewResponse>> UpdateAsync(Guid viewId, SavedViewUpdate input, bool canManageShared, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var invalid = Validate(input.Name, input.Query);
        if (invalid is not null)
        {
            return invalid;
        }

        var view = await FindVisibleAsync(viewId, cancellationToken);
        if (view is null)
        {
            return SavedViewErrors.NotFound;
        }

        if (!view.CanBeChangedBy(actor.UserId, canManageShared))
        {
            return SavedViewErrors.SharingNotAllowed;
        }

        view.Update(input.Name, input.Query);
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(view);
    }

    public async Task<Result> RemoveAsync(Guid viewId, bool canManageShared, CancellationToken cancellationToken)
    {
        var view = await FindVisibleAsync(viewId, cancellationToken);
        if (view is null)
        {
            return SavedViewErrors.NotFound;
        }

        if (!view.CanBeChangedBy(actor.UserId, canManageShared))
        {
            return SavedViewErrors.SharingNotAllowed;
        }

        db.SavedViews.Remove(view);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private SavedViewResponse ToResponse(SavedView view) =>
        new(view.Id, view.Board, view.Name, view.Query, view.IsShared, view.OwnerId is not null && view.OwnerId == actor.UserId);

    private Task<SavedView?> FindVisibleAsync(Guid viewId, CancellationToken cancellationToken)
    {
        var userId = actor.UserId;
        return db.SavedViews.FirstOrDefaultAsync(view => view.Id == viewId && (view.OwnerId == null || view.OwnerId == userId), cancellationToken);
    }

    private static Error? Validate(string? name, string? query)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > SavedView.MaxNameLength)
        {
            return SavedViewErrors.Field("name", $"Dê um nome de até {SavedView.MaxNameLength} caracteres.");
        }

        return query is null || query.Length > SavedView.MaxQueryLength
            ? SavedViewErrors.Field("query", "Os filtros desta visão não cabem; tire alguns e tente de novo.")
            : null;
    }
}

public static class ViewsModelBuilderExtensions
{
    /// <summary>A tabela <c>saved_views</c> no modelo do app, com chave para a empresa e para o dono. A migration é gerada no app.</summary>
    public static ModelBuilder AddFoundationViews<TTenant>(this ModelBuilder modelBuilder)
        where TTenant : TenantBase
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<SavedView>(builder =>
        {
            builder.ToTable("saved_views");
            builder.Property(view => view.Board).HasMaxLength(SavedView.MaxBoardLength);
            builder.Property(view => view.Name).HasMaxLength(SavedView.MaxNameLength);
            builder.Property(view => view.Query).HasMaxLength(SavedView.MaxQueryLength);
            builder.HasOne<TTenant>().WithMany().HasForeignKey(view => view.TenantId).OnDelete(DeleteBehavior.Cascade);

            // A visão pessoal some com a pessoa; a da equipe fica.
            builder.HasOne<User>().WithMany().HasForeignKey(view => view.OwnerId).OnDelete(DeleteBehavior.Cascade);

            // As visões de uma lista: as da equipe e as de uma pessoa.
            builder.HasIndex(view => new { view.TenantId, view.Board, view.OwnerId });
        });
        return modelBuilder;
    }
}

public static class ViewsDependencyInjection
{
    /// <summary>
    /// As visões salvas (<see cref="SavedViewBook"/>). O contexto do app implementa <see cref="IViewsDbContext"/>;
    /// <paramref name="configure"/> dá as listas e a permissão das visões da equipe (obrigatória). Sem lista, as rotas existem e recusam qualquer quadro; o app soma as listas conforme ganha telas.
    /// </summary>
    public static IServiceCollection AddFoundationViews<TContext>(this IServiceCollection services, Action<ViewsOptions> configure)
        where TContext : DbContext, IViewsDbContext
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<ViewsOptions>()
            .Configure(configure)
            .Validate(options => !string.IsNullOrWhiteSpace(options.ManageSharedPermission), "Views: dê a permissão das visões da equipe (ManageSharedPermission).")
            .ValidateOnStart();
        services.TryAddScoped<IViewsDbContext>(provider => provider.GetRequiredService<TContext>());
        services.TryAddScoped<SavedViewBook>();
        return services;
    }
}
