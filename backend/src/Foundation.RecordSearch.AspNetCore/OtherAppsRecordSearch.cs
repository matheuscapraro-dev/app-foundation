using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foundation.Domain;
using Foundation.ServiceAuth;

namespace Foundation.RecordSearch.AspNetCore;

/// <summary>
/// Pergunta a outro app do ecossistema, em nome de quem está logado: quem decide o que a pessoa vê é o app chamado,
/// com o papel dela lá. A busca é um a mais na tela, então nada do outro app vira erro: fora do ar, sem busca ou sem
/// acesso, a resposta é <see cref="RecordSearchResponse.Available"/> falso.
/// </summary>
public sealed partial class OtherAppsRecordSearch(
    IHttpClientFactory clients,
    IOptions<ServiceAuthOptions> services,
    ILogger<OtherAppsRecordSearch> logger)
{
    /// <summary>Quem digita não espera mais que isto por outro app.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(4);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="app">O app pelo nome das chamadas entre apps (<c>ServiceAuth:Services:{app}</c>).</param>
    public async Task<Result<RecordSearchResponse>> SearchAsync(string app, string? text, int? limit, CancellationToken cancellationToken)
    {
        var typed = text?.Trim() ?? string.Empty;
        if (typed.Length is < RecordSearchLimits.MinTextLength or > RecordSearchLimits.MaxTextLength)
        {
            return RecordSearchErrors.InvalidQuery;
        }

        if (!services.Value.Services.ContainsKey(app))
        {
            return RecordSearchResponse.Unavailable(app);
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(Timeout);
        try
        {
            using var http = clients.CreateClient(ServiceClientDependencyInjection.ClientName(app));
            var take = Math.Clamp(limit ?? RecordSearchLimits.DefaultLimit, 1, RecordSearchLimits.MaxLimit);
            using var response = await http.GetAsync(
                $"{RecordSearchRoutes.Service.TrimStart('/')}?q={Uri.EscapeDataString(typed)}&limit={take}", deadline.Token);
            if (!response.IsSuccessStatusCode)
            {
                // 403 (a pessoa não entra lá) e 404 (o app ainda não tem busca) são esperados; o resto fica no log.
                if ((int)response.StatusCode is not (403 or 404))
                {
                    LogRefused(app, (int)response.StatusCode);
                }

                return RecordSearchResponse.Unavailable(app);
            }

            return await response.Content.ReadFromJsonAsync<RecordSearchResponse>(Json, deadline.Token) is { Groups: not null } found
                ? found
                : RecordSearchResponse.Unavailable(app);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or InvalidOperationException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogUnreachable(app, exception.GetType().Name);
            return RecordSearchResponse.Unavailable(app);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Busca de registros: {App} respondeu {Status}")]
    private partial void LogRefused(string app, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Busca de registros: {App} fora de alcance ({Kind})")]
    private partial void LogUnreachable(string app, string kind);
}
