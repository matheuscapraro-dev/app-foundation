using Microsoft.EntityFrameworkCore;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Notifications;

/// <summary>Um tópico e o que a pessoa recebe dele por cada canal de fora.</summary>
/// <param name="Channels">Canal (<see cref="NotificationChannels"/>) → ligado.</param>
public sealed record NotificationTopicPreference(string Topic, IReadOnlyDictionary<string, bool> Channels);

public sealed record NotificationPreferencesResponse(IReadOnlyList<NotificationTopicPreference> Topics);

/// <summary>As escolhas da pessoa logada, na empresa da sessão: por tópico e canal, por cima do padrão dos tipos.</summary>
public sealed class NotificationPreferencesService(
    INotificationsDbContext db,
    INotificationKinds kinds,
    IUserContext currentUser,
    TimeProvider timeProvider)
{
    public async Task<NotificationPreferencesResponse> GetAsync(CancellationToken cancellationToken)
    {
        var userId = Me();
        var chosen = await db.NotificationPreferences
            .AsNoTracking()
            .Where(preference => preference.UserId == userId)
            .ToListAsync(cancellationToken);

        return new NotificationPreferencesResponse(
        [
            .. kinds.Topics.Select(topic => new NotificationTopicPreference(
                topic,
                NotificationChannels.All.ToDictionary(
                    channel => channel,
                    channel => chosen.FirstOrDefault(preference => preference.Topic == topic && preference.Channel == channel)?.Enabled
                        ?? DefaultFor(topic, channel),
                    StringComparer.Ordinal))),
        ]);
    }

    /// <summary>Grava o que a pessoa escolheu; tópico ou canal que o app não conhece é recusado.</summary>
    public async Task<Result<NotificationPreferencesResponse>> UpdateAsync(
        IReadOnlyList<NotificationTopicPreference> topics,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(topics);
        var known = kinds.Topics;
        if (topics.Any(topic => !known.Contains(topic.Topic, StringComparer.Ordinal)
            || topic.Channels.Keys.Any(channel => !NotificationChannels.All.Contains(channel, StringComparer.Ordinal))))
        {
            return Error.Validation(new Dictionary<string, string[]> { ["topics"] = ["Tópico ou canal desconhecido."] });
        }

        var userId = Me();
        var now = timeProvider.GetUtcNow();
        var existing = await db.NotificationPreferences.Where(preference => preference.UserId == userId).ToListAsync(cancellationToken);
        foreach (var topic in topics)
        {
            foreach (var (channel, enabled) in topic.Channels)
            {
                var row = existing.FirstOrDefault(preference => preference.Topic == topic.Topic && preference.Channel == channel);
                if (row is null)
                {
                    db.NotificationPreferences.Add(NotificationPreference.For(userId, topic.Topic, channel, enabled, now));
                }
                else
                {
                    row.Set(enabled, now);
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(cancellationToken);
    }

    /// <summary>O padrão de um tópico num canal: ligado se algum tipo do tópico liga.</summary>
    private bool DefaultFor(string topic, string channel) =>
        kinds.All.Any(kind => kind.Topic == topic && kind.DefaultsTo(channel));

    private Guid Me() => currentUser.UserId ?? throw new InvalidOperationException("As preferências de avisos exigem quem está logado.");
}
