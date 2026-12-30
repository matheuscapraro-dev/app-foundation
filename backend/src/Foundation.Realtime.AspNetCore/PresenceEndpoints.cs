using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Foundation.Application;

namespace Foundation.Realtime.AspNetCore;

/// <summary>Quem mais está com o registro aberto, e em quantos segundos a tela deve dar o próximo sinal.</summary>
public sealed record PresenceResponse(IReadOnlyList<PersonPresence> People, int RefreshSeconds);

/// <summary>
/// A presença nos registros: a tela aberta dá sinal de tempos em tempos e recebe quem mais está ali. A
/// resposta traz só ids da equipe da própria empresa; o nome sai da equipe que a tela já conhece.
/// </summary>
public static class PresenceEndpoints
{
    /// <summary>
    /// <c>PUT</c> e <c>DELETE {pattern}/{recordType}/{recordId}</c> (padrão <c>/presence</c>, dentro do grupo da
    /// API). Exige a sessão de uma empresa; aplique no grupo devolvido a permissão de uso do app.
    /// </summary>
    public static RouteGroupBuilder MapFoundationPresence(this IEndpointRouteBuilder routes, string pattern = "/presence")
    {
        ArgumentNullException.ThrowIfNull(routes);
        var group = routes.MapGroup(pattern).WithTags("Presence");

        group.MapPut("/{recordType}/{recordId}", async Task<Results<Ok<PresenceResponse>, ProblemHttpResult>> (
                string recordType,
                string recordId,
                IUserContext currentUser,
                IRecordPresence presence,
                CancellationToken cancellationToken) =>
            {
                if (currentUser is not { TenantId: { } tenantId, UserId: { } userId })
                {
                    return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized);
                }

                if (PresenceRecord.TryCreate(recordType, recordId) is not { } record)
                {
                    return UnknownRecord();
                }

                var people = await presence.StayAsync(tenantId, userId, record, cancellationToken);
                return TypedResults.Ok(new PresenceResponse(people, (int)PresenceOptions.Interval.TotalSeconds));
            })
            .WithName("StayOnRecord")
            .WithSummary("Diz que a pessoa está com o registro aberto e devolve quem mais está.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapDelete("/{recordType}/{recordId}", async Task<Results<NoContent, ProblemHttpResult>> (
                string recordType,
                string recordId,
                IUserContext currentUser,
                IRecordPresence presence,
                CancellationToken cancellationToken) =>
            {
                if (currentUser is not { TenantId: { } tenantId, UserId: { } userId })
                {
                    return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized);
                }

                if (PresenceRecord.TryCreate(recordType, recordId) is not { } record)
                {
                    return UnknownRecord();
                }

                await presence.LeaveAsync(tenantId, userId, record, cancellationToken);
                return TypedResults.NoContent();
            })
            .WithName("LeaveRecord")
            .WithSummary("Diz que a pessoa fechou o registro.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return group;
    }

    private static ProblemHttpResult UnknownRecord() =>
        TypedResults.Problem(detail: "O registro informado não é válido.", statusCode: StatusCodes.Status400BadRequest);
}
