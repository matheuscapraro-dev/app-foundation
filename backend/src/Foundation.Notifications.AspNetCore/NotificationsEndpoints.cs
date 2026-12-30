using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Foundation.Web;

namespace Foundation.Notifications.AspNetCore;

/// <summary>Ler todos de um tópico ou de um alvo (a tela do alvo aberta); sem nenhum dos dois, todos.</summary>
public sealed record MarkAllNotificationsRead(string? Topic = null, string? Target = null);

/// <summary>Os avisos que estavam na tela quando a pessoa abriu a lista.</summary>
public sealed record MarkNotificationsSeen(IReadOnlyList<Guid> Ids);

public sealed record UpdateNotificationPreferences(IReadOnlyList<NotificationTopicPreference> Topics);

/// <summary>As rotas da central de avisos da pessoa logada, na empresa da sessão.</summary>
public static class NotificationsEndpoints
{
    /// <summary>
    /// <c>{pattern}</c> (padrão <c>/notifications</c>, dentro do grupo da API): lista, resumo, ler, não lido,
    /// arquivar, voltar, ler todos, vistos e preferências. Basta estar logado numa empresa; cada pessoa só
    /// alcança os próprios avisos.
    /// </summary>
    public static RouteGroupBuilder MapFoundationNotifications(this IEndpointRouteBuilder routes, string pattern = "/notifications")
    {
        ArgumentNullException.ThrowIfNull(routes);
        var group = routes.MapGroup(pattern).WithTags("Notifications").RequireAuthorization();

        group.MapGet("/", async (
                NotificationCenter center,
                bool? unread,
                bool? archived,
                string? topic,
                string? target,
                string? cursor,
                int? limit,
                CancellationToken cancellationToken) =>
                (await center.ListAsync(
                    new NotificationListQuery(unread ?? false, archived ?? false, topic, target, cursor, limit ?? NotificationCenter.DefaultLimit),
                    cancellationToken)).ToOk())
            .WithName("ListNotifications")
            .WithSummary("Os avisos da pessoa, do mais recente para o mais antigo, em páginas.");

        group.MapGet("/summary", (NotificationCenter center, CancellationToken cancellationToken) => center.SummaryAsync(cancellationToken))
            .WithName("GetNotificationSummary")
            .WithSummary("Não lidos, não vistos e não lidos por tópico (o sino e as abas da central).");

        group.MapPost("/{id:guid}/read", async (Guid id, NotificationCenter center, CancellationToken cancellationToken) =>
                (await center.MarkReadAsync(id, cancellationToken)).ToNoContent())
            .WithName("MarkNotificationRead");

        group.MapPost("/{id:guid}/unread", async (Guid id, NotificationCenter center, CancellationToken cancellationToken) =>
                (await center.MarkUnreadAsync(id, cancellationToken)).ToNoContent())
            .WithName("MarkNotificationUnread");

        group.MapPost("/{id:guid}/archive", async (Guid id, NotificationCenter center, CancellationToken cancellationToken) =>
                (await center.ArchiveAsync(id, cancellationToken)).ToNoContent())
            .WithName("ArchiveNotification");

        group.MapPost("/{id:guid}/restore", async (Guid id, NotificationCenter center, CancellationToken cancellationToken) =>
                (await center.RestoreAsync(id, cancellationToken)).ToNoContent())
            .WithName("RestoreNotification");

        group.MapPost("/read", async (MarkAllNotificationsRead body, NotificationCenter center, CancellationToken cancellationToken) =>
            {
                await center.MarkAllReadAsync(body.Topic, body.Target, cancellationToken);
                return Results.NoContent();
            })
            .WithName("MarkAllNotificationsRead");

        group.MapPost("/seen", async (MarkNotificationsSeen body, NotificationCenter center, CancellationToken cancellationToken) =>
            {
                await center.MarkSeenAsync(body.Ids, cancellationToken);
                return Results.NoContent();
            })
            .WithName("MarkNotificationsSeen");

        group.MapGet("/preferences", (NotificationPreferencesService preferences, CancellationToken cancellationToken) =>
                preferences.GetAsync(cancellationToken))
            .WithName("GetNotificationPreferences");

        group.MapPut("/preferences", async (UpdateNotificationPreferences body, NotificationPreferencesService preferences, CancellationToken cancellationToken) =>
                (await preferences.UpdateAsync(body.Topics, cancellationToken)).ToOk())
            .WithName("UpdateNotificationPreferences");

        return group;
    }
}
