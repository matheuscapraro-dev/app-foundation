namespace Foundation.Notifications;

/// <summary>Os canais de fora do app. O aviso no app (o sino) sempre chega.</summary>
public static class NotificationChannels
{
    public const string Email = "email";

    public static readonly IReadOnlyList<string> All = [Email];
}

/// <summary>
/// Um tipo de aviso que o app registra (<see cref="NotificationsDependencyInjection.AddNotificationKind"/>).
/// </summary>
/// <param name="Name">Nome estável, gravado e exposto na API (<c>task.assigned</c>): não renomear.</param>
/// <param name="Topic">Agrupa na tela (filtro da central) e nas preferências (<c>assignment</c>, <c>mention</c>).</param>
/// <param name="Priority">Quando motivos se somam num aviso só, o de prioridade maior dá o tipo.</param>
/// <param name="Channels">Os canais de fora ligados por padrão (<see cref="NotificationChannels"/>); a pessoa muda por tópico.</param>
/// <param name="EmailAfter">Quanto esperar a pessoa ler antes do e-mail (só sai se continuar não lido).</param>
/// <param name="TracksReceipts">Quem causou o aviso acompanha se ele chegou e foi lido (a menção).</param>
public sealed record NotificationKind(
    string Name,
    string Topic,
    int Priority,
    IReadOnlyList<string> Channels,
    TimeSpan? EmailAfter = null,
    bool TracksReceipts = false)
{
    /// <summary>O padrão do e-mail: dez minutos para a pessoa ver no app antes.</summary>
    public static readonly TimeSpan DefaultEmailAfter = TimeSpan.FromMinutes(10);

    public bool DefaultsTo(string channel) => Channels.Contains(channel, StringComparer.Ordinal);

    public TimeSpan EmailWait => EmailAfter ?? DefaultEmailAfter;
}

/// <summary>Os tipos de aviso do app, com o tópico e o padrão de cada um.</summary>
public interface INotificationKinds
{
    IReadOnlyCollection<NotificationKind> All { get; }

    /// <summary>O tipo registrado, ou nulo (um tipo que saiu do app: o aviso antigo continua na lista).</summary>
    NotificationKind? Find(string name);

    /// <summary>Os tópicos, na ordem em que os tipos foram registrados.</summary>
    IReadOnlyList<string> Topics { get; }
}

internal sealed class NotificationKindRegistry(IEnumerable<NotificationKind> kinds) : INotificationKinds
{
    private readonly Dictionary<string, NotificationKind> _byName = Index(kinds);

    public IReadOnlyCollection<NotificationKind> All => _byName.Values;

    public IReadOnlyList<string> Topics => [.. _byName.Values.Select(kind => kind.Topic).Distinct(StringComparer.Ordinal)];

    public NotificationKind? Find(string name) => _byName.GetValueOrDefault(name);

    private static Dictionary<string, NotificationKind> Index(IEnumerable<NotificationKind> kinds)
    {
        var byName = new Dictionary<string, NotificationKind>(StringComparer.Ordinal);
        foreach (var kind in kinds)
        {
            if (!byName.TryAdd(kind.Name, kind))
            {
                throw new InvalidOperationException($"O tipo de aviso '{kind.Name}' foi registrado duas vezes.");
            }

            if (kind.Name.Length > Notification.MaxKindLength || kind.Topic.Length > NotificationPreference.MaxTopicLength)
            {
                throw new InvalidOperationException($"O tipo de aviso '{kind.Name}' tem nome ou tópico longo demais.");
            }

            if (kind.Channels.Except(NotificationChannels.All, StringComparer.Ordinal).Any())
            {
                throw new InvalidOperationException($"O tipo de aviso '{kind.Name}' pede um canal desconhecido.");
            }
        }

        return byName;
    }
}
