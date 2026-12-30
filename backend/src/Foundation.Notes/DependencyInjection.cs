using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Foundation.Application;
using Foundation.Files;
using Foundation.Notifications;

namespace Foundation.Notes;

/// <summary>
/// Ligação das notas no app. Precisa dos arquivos (<c>AddFoundationFiles</c>) e dos avisos
/// (<c>AddFoundationNotifications</c>) ligados; o contexto do app implementa <see cref="INotesDbContext"/>
/// (tabelas com <see cref="NotesModelBuilderExtensions.AddFoundationNotes"/>), o app registra o
/// <see cref="INoteTargets"/> e inclui <c>typeof(Note).Assembly</c> nos assemblies de <c>AddDomainEventOutbox</c>.
/// </summary>
public static class NotesDependencyInjection
{
    /// <summary>
    /// A leitura e a escrita das notas, o aviso de menção (tipo <see cref="NoteNames.MentionKind"/>, já
    /// registrado, com o texto escrito aqui), o uso de arquivo dos anexos e o aviso às telas abertas.
    /// </summary>
    /// <param name="app">O identificador do app nos alvos (<c>tasks</c>): as notas viram alvo <c>&lt;app&gt;/note/&lt;id&gt;</c> nos avisos.</param>
    public static IServiceCollection AddFoundationNotes<TContext>(this IServiceCollection services, string app)
        where TContext : DbContext, INotesDbContext
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(app);
        services.Configure<NotesOptions>(options => options.App = app);
        services.TryAddScoped<INotesDbContext>(provider => provider.GetRequiredService<TContext>());
        services.TryAddScoped<NoteBook>();
        services.TryAddScoped<NoteEditor>();

        services.AddNotificationKind(new NotificationKind(
            NoteNames.MentionKind,
            NoteNames.MentionTopic,
            Priority: 40,
            NotificationChannels.All,
            TracksReceipts: true));
        services.AddScoped<INotificationRenderer, NoteMentionRenderer>();
        services.AddFilePolicy(NotePolicies.Attachment);
        services.AddStoredFileUsage<NoteFileUsage>();

        services.AddScoped<IDomainEventHandler<NoteChanged>, NoteRealtimeNotifier>();
        services.AddScoped<IDomainEventHandler<NoteDeleted>, NoteRealtimeNotifier>();
        services.AddScoped<IDomainEventHandler<NoteMentioned>, NoteMentionNotifier>();
        services.AddScoped<IDomainEventHandler<NoteUnmentioned>, NoteMentionNotifier>();
        return services;
    }
}
