using Microsoft.EntityFrameworkCore;
using Foundation.Identity;

namespace Foundation.Notifications;

public static class NotificationsModelBuilderExtensions
{
    /// <summary>
    /// As tabelas dos avisos (<c>notifications</c>, <c>notification_preferences</c> e
    /// <c>notify_channel_links</c>) no modelo do app, com chave para a empresa <typeparamref name="TTenant"/>
    /// e para a pessoa. A migration é gerada no app; o filtro de empresa vem do <c>PlatformDbContext</c>.
    /// </summary>
    public static ModelBuilder AddFoundationNotifications<TTenant>(this ModelBuilder modelBuilder)
        where TTenant : TenantBase
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<Notification>(builder =>
        {
            builder.ToTable("notifications");
            builder.Property(notification => notification.Kind).HasMaxLength(Notification.MaxKindLength);
            builder.Property(notification => notification.Target).HasMaxLength(Notification.MaxTargetLength);
            builder.Property(notification => notification.Anchor).HasMaxLength(Notification.MaxAnchorLength);

            builder.HasOne<TTenant>().WithMany().HasForeignKey(notification => notification.TenantId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne<User>().WithMany().HasForeignKey(notification => notification.RecipientId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne<User>().WithMany().HasForeignKey(notification => notification.ActorId).OnDelete(DeleteBehavior.SetNull);

            // A lista da pessoa, do mais recente para o mais antigo.
            builder.HasIndex(notification => new { notification.TenantId, notification.RecipientId, notification.LastOccurredAt, notification.Id })
                .IsDescending(false, false, true, true);

            // O sino (não lidos) e a junção de motivos sobre o mesmo alvo.
            builder.HasIndex(notification => new { notification.TenantId, notification.RecipientId })
                .HasFilter("read_at IS NULL")
                .HasDatabaseName("ix_notifications_unread");
            builder.HasIndex(notification => new { notification.TenantId, notification.Target, notification.RecipientId })
                .HasFilter("read_at IS NULL")
                .HasDatabaseName("ix_notifications_open_target");

            // A fila dos e-mails.
            builder.HasIndex(notification => notification.EmailDueAt).HasFilter("email_due_at IS NOT NULL");
        });

        modelBuilder.Entity<NotificationPreference>(builder =>
        {
            builder.ToTable("notification_preferences");
            builder.Property(preference => preference.Topic).HasMaxLength(NotificationPreference.MaxTopicLength);
            builder.Property(preference => preference.Channel).HasMaxLength(NotificationPreference.MaxChannelLength);
            builder.HasIndex(preference => new { preference.TenantId, preference.UserId, preference.Topic, preference.Channel }).IsUnique();
            builder.HasOne<TTenant>().WithMany().HasForeignKey(preference => preference.TenantId).OnDelete(DeleteBehavior.Cascade);
            builder.HasOne<User>().WithMany().HasForeignKey(preference => preference.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        return modelBuilder;
    }
}
