using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.RecordSearch;

/// <summary>Um registro achado, pronto para a tela.</summary>
/// <param name="Path">O caminho no front do app que respondeu.</param>
/// <param name="Url">O endereço inteiro, para quem abre a partir de outro app.</param>
public sealed record RecordHit(string Id, string Title, string? Subtitle, string Path, string Url);

/// <summary>Os achados de um tipo.</summary>
public sealed record RecordGroup(string Kind, string Label, IReadOnlyList<RecordHit> Hits);

/// <param name="App">O nome do app que respondeu, para as pessoas.</param>
/// <param name="Available">Falso quando o outro app não respondeu, não tem busca ou a pessoa não entra nele.</param>
public sealed record RecordSearchResponse(string App, bool Available, IReadOnlyList<RecordGroup> Groups)
{
    public static RecordSearchResponse Unavailable(string app) => new(app, false, []);
}

public static class RecordSearchLimits
{
    /// <summary>Um código curto já diz muito ("63", "P-7"): a busca sai com duas letras.</summary>
    public const int MinTextLength = 2;

    public const int MaxTextLength = 100;

    public const int DefaultLimit = 5;

    public const int MaxLimit = 10;
}

public static class RecordSearchErrors
{
    public static readonly Error InvalidQuery = Error.Validation(new Dictionary<string, string[]>
    {
        ["q"] = [$"Escreva de {RecordSearchLimits.MinTextLength} a {RecordSearchLimits.MaxTextLength} letras."],
    });
}

/// <summary>
/// Pergunta a cada fonte do app o que casa com o texto. As fontes rodam uma por vez (dividem o contexto do banco da
/// requisição), e a que falha fica de fora sem derrubar as outras.
/// </summary>
public sealed partial class RecordFinder(
    IEnumerable<IRecordSource> sources,
    IOptions<AppOptions> app,
    ILogger<RecordFinder> logger)
{
    /// <param name="hasPermission">Se quem pergunta tem a permissão; fonte sem permissão não é consultada.</param>
    public async Task<Result<RecordSearchResponse>> SearchAsync(
        string? text,
        int? limit,
        Func<string, bool> hasPermission,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hasPermission);
        var typed = text?.Trim() ?? string.Empty;
        if (typed.Length is < RecordSearchLimits.MinTextLength or > RecordSearchLimits.MaxTextLength)
        {
            return RecordSearchErrors.InvalidQuery;
        }

        var take = Math.Clamp(limit ?? RecordSearchLimits.DefaultLimit, 1, RecordSearchLimits.MaxLimit);
        var groups = new List<RecordGroup>();
        foreach (var source in sources.Where(source => source.Permission is null || hasPermission(source.Permission)))
        {
            var matches = await SearchAsync(source, typed, take, cancellationToken);
            if (matches.Count > 0)
            {
                groups.Add(new RecordGroup(source.Kind, source.Label, [.. matches.Take(take).Select(ToHit)]));
            }
        }

        return new RecordSearchResponse(app.Value.ProductName, Available: true, groups);
    }

    private async Task<IReadOnlyList<RecordMatch>> SearchAsync(IRecordSource source, string text, int limit, CancellationToken cancellationToken)
    {
        try
        {
            return await source.SearchAsync(text, limit, cancellationToken);
        }
#pragma warning disable CA1031 // Qualquer falha de uma fonte: a busca segue com as outras, e o motivo fica no log.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogSourceFailed(exception, source.Kind);
            return [];
        }
    }

    private RecordHit ToHit(RecordMatch match) =>
        new(match.Id, match.Title, string.IsNullOrWhiteSpace(match.Subtitle) ? null : match.Subtitle, match.Path, app.Value.LinkTo(match.Path));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Busca de registros: a fonte {Kind} falhou")]
    private partial void LogSourceFailed(Exception exception, string kind);
}

public static class RecordSearchDependencyInjection
{
    /// <summary>Um tipo de registro que o app acha. Inclui a busca (<see cref="RecordFinder"/>); os tipos saem na ordem em que são registrados.</summary>
    public static IServiceCollection AddRecordSource<TSource>(this IServiceCollection services)
        where TSource : class, IRecordSource
    {
        services.TryAddScoped<RecordFinder>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRecordSource, TSource>());
        return services;
    }
}
