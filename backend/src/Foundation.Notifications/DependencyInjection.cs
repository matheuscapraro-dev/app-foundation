using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Foundation.Application;
using Foundation.Identity;

namespace Foundation.Notifications;

/// <summary>
/// Ligação dos avisos no app. O contexto do app implementa
/// <see cref="INotificationsDbContext"/> (tabelas com <see cref="NotificationsModelBuilderExtensions.AddFoundationNotifications"/>);
/// o app registra os tipos (<see cref="AddNotificationKind"/>) e o <see cref="INotificationRenderer"/>, e inclui
/// <c>typeof(Notification).Assembly</c> nos assemblies de <c>AddDomainEventOutbox</c>.
/// </summary>
public static class NotificationsDependencyInjection
{
    /// <summary>Criar e juntar avisos (<see cref="INotifier"/>), a central e as preferências, e o aviso nas telas abertas.</summary>
    public static IServiceCollection AddFoundationNotifications<TContext>(this IServiceCollection services)
        where TContext : DbContext, INotificationsDbContext
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<INotificationKinds>(provider => new NotificationKindRegistry(provider.GetServices<NotificationKind>()));
        services.TryAddScoped<INotificationsDbContext>(provider => provider.GetRequiredService<TContext>());
        services.TryAddScoped<NotificationPreferenceReader>();
        services.TryAddScoped<INotifier, Notifier>();
        services.TryAddScoped(provider => new NotificationResponder(
            provider.GetRequiredService<IIdentityDbContext>(),
            provider.GetRequiredService<INotificationKinds>(),
            provider.GetServices<INotificationRenderer>()));
        services.TryAddScoped<NotificationCenter>();
        services.TryAddScoped<NotificationPreferencesService>();

        services.AddScoped<IDomainEventHandler<NotificationCreated>, NotificationRealtimeNotifier>();
        services.AddScoped<IDomainEventHandler<NotificationRecurred>, NotificationRealtimeNotifier>();
        services.AddScoped<IDomainEventHandler<NotificationsRead>, NotificationRealtimeNotifier>();
        services.AddScoped<IDomainEventHandler<NotificationsSeen>, NotificationRealtimeNotifier>();
        services.AddScoped<IDomainEventHandler<NotificationDelivered>, NotificationRealtimeNotifier>();
        return services;
    }

    /// <summary>Um tipo de aviso do app.</summary>
    public static IServiceCollection AddNotificationKind(this IServiceCollection services, NotificationKind kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        services.AddSingleton(kind);
        return services;
    }

    /// <summary>
    /// O e-mail dos avisos não lidos, em lote por pessoa (seção <see cref="NotificationEmailOptions.SectionName"/>).
    /// Ligue num processo que entrega (o worker); precisa do <c>IEmailSender</c> e do <c>AppOptions</c> do app.
    /// </summary>
    public static IServiceCollection AddFoundationNotificationEmails<TContext>(this IServiceCollection services)
        where TContext : DbContext, INotificationsDbContext
    {
        services.AddOptions<NotificationEmailOptions>()
            .BindConfiguration(NotificationEmailOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.TryAddScoped<NotificationEmails>();
        services.TryAddScoped<NotificationEmailDigest>();
        services.TryAddSingleton<NotificationEmailSweep<TContext>>();
        services.AddHostedService<NotificationEmailSweepService<TContext>>();
        return services;
    }
}
