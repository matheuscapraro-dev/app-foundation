using Foundation.Domain;

namespace Foundation.Notifications;

/// <summary>
/// O que a pessoa escolheu para um tópico num canal de fora (e-mail), nesta empresa. Sem linha,
/// vale o padrão dos tipos do tópico (<see cref="NotificationKind.Channels"/>). O aviso no app sempre chega.
/// </summary>
public sealed class NotificationPreference : Entity, ITenantOwned
{
    public const int MaxTopicLength = 60;
    public const int MaxChannelLength = 20;

    private NotificationPreference()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public string Topic { get; private set; } = null!;

    /// <summary><see cref="NotificationChannels.Email"/>.</summary>
    public string Channel { get; private set; } = null!;

    public bool Enabled { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static NotificationPreference For(Guid userId, string topic, string channel, bool enabled, DateTimeOffset now) =>
        new() { UserId = userId, Topic = topic, Channel = channel, Enabled = enabled, UpdatedAt = now };

    public void Set(bool enabled, DateTimeOffset now)
    {
        Enabled = enabled;
        UpdatedAt = now;
    }
}
