using Foundation.Notifications;

namespace TemplateApp.Application.Notifications;

/// <summary>
/// Escreve os avisos do app para o sino e o e-mail: a frase, um trecho opcional e o caminho no
/// front. Recebe vários de uma vez: busque em lote o que os alvos apontam (uma consulta por tipo de alvo,
/// pelo <c>IAppDbContext</c>). O aviso cujo alvo sumiu fica fora do resultado e sai da lista.
/// </summary>
internal sealed class AppNotificationRenderer : INotificationRenderer
{
    public Task<IReadOnlyDictionary<Guid, RenderedNotification>> RenderAsync(
        IReadOnlyList<NotificationToRender> notifications,
        CancellationToken cancellationToken)
    {
        var rendered = new Dictionary<Guid, RenderedNotification>(notifications.Count);
        foreach (var notification in notifications)
        {
            if (AppTargets.TryParse(notification.Target, out var type, out var id) &&
                Render(notification, type, id) is { } text)
            {
                rendered[notification.Id] = text;
            }
        }

        return Task.FromResult<IReadOnlyDictionary<Guid, RenderedNotification>>(rendered);
    }

    /// <summary>
    /// Um caso por tipo de alvo, por exemplo:
    /// <c>"task" =&gt; new($"{actor} passou para você a tarefa {title}", null, $"/tasks/{id}")</c>.
    /// </summary>
    private static RenderedNotification? Render(NotificationToRender notification, string type, Guid id) =>
        (type, notification.Kind, id) switch
        {
            _ => null,
        };
}
