using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Application.Email;
using Foundation.Identity;

namespace Foundation.Notifications;

public sealed class NotificationEmailOptions
{
    public const string SectionName = "Notifications:Email";

    /// <summary>Liga a varredura dos e-mails (no processo que entrega: o worker).</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>De quanto em quanto tempo a fila é varrida.</summary>
    [Range(typeof(TimeSpan), "00:00:00.050", "01:00:00")]
    public TimeSpan SweepInterval { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Onde a pessoa escolhe os avisos que chegam por e-mail, no front do app.</summary>
    [Required]
    public string SettingsPath { get; init; } = "/settings#avisos";
}

/// <summary>
/// O e-mail dos avisos que ficaram sem ler. Um aviso vira um e-mail direto ao ponto (o que houve, o
/// complemento quando há, e o botão para lá); vários viram uma lista num e-mail só. O texto é o que o app
/// escreveu (<see cref="INotificationRenderer"/>); tudo é escapado aqui.
/// </summary>
internal sealed class NotificationEmails(IOptions<AppOptions> appOptions, IOptions<NotificationEmailOptions> emailOptions)
{
    /// <summary>Quantos avisos o e-mail lista; os demais viram "e mais N".</summary>
    public const int MaxListed = 10;

    private const string QuoteStyle = "margin:16px 0;padding:8px 16px;border-left:3px solid #d1d5db;color:#374151";

    private readonly AppOptions _app = appOptions.Value;

    /// <param name="notices">Do mais novo para o mais antigo.</param>
    public EmailMessage Notices(string to, string toName, string companyName, IReadOnlyList<RenderedNotification> notices)
    {
        ArgumentOutOfRangeException.ThrowIfZero(notices.Count);
        return notices.Count == 1 ? Single(to, toName, companyName, notices[0]) : Digest(to, toName, companyName, notices);
    }

    private EmailMessage Single(string to, string toName, string companyName, RenderedNotification notice)
    {
        var link = _app.LinkTo(notice.Path);
        var html = EmailLayout.Page(string.Concat(
            EmailLayout.Muted(companyName),
            EmailLayout.Paragraph(notice.Title),
            notice.Body is null ? string.Empty : $"""<blockquote style="{QuoteStyle}">{EmailLayout.Encode(notice.Body)}</blockquote>""",
            EmailLayout.Button("Abrir", link),
            Footer()));

        var text = string.Join("\n\n", [notice.Title, .. new[] { notice.Body }.OfType<string>(), $"Abrir: {link}", FooterText()]);
        return new EmailMessage(to, toName, notice.Title, html, text);
    }

    private EmailMessage Digest(string to, string toName, string companyName, IReadOnlyList<RenderedNotification> notices)
    {
        var listed = notices.Take(MaxListed).ToList();
        var rest = notices.Count - listed.Count;
        var lead = $"Você tem {notices.Count} avisos esperando no {_app.ProductName}:";
        var more = rest > 0 ? $"E mais {rest}, no sininho do {_app.ProductName}." : null;

        var items = string.Concat(listed.Select(notice => $"""
            <li style="margin:0 0 16px">
              <a href="{EmailLayout.Encode(_app.LinkTo(notice.Path))}" style="color:#111827">{EmailLayout.Encode(notice.Title)}</a>
              {(notice.Body is null ? string.Empty : $"""<div style="color:#6b7280">{EmailLayout.Encode(notice.Body)}</div>""")}
            </li>
            """));

        var html = EmailLayout.Page(string.Concat(
            EmailLayout.Muted(companyName),
            EmailLayout.Paragraph(lead),
            $"""<ul style="padding-left:20px;margin:16px 0">{items}</ul>""",
            more is null ? string.Empty : EmailLayout.Paragraph(more),
            EmailLayout.Button($"Abrir o {_app.ProductName}", _app.LinkTo("/")),
            Footer()));

        var lines = listed.Select(notice =>
            notice.Body is null
                ? $"- {notice.Title}\n  {_app.LinkTo(notice.Path)}"
                : $"- {notice.Title}: {notice.Body}\n  {_app.LinkTo(notice.Path)}");
        var text = string.Join("\n\n", [lead, .. lines, .. new[] { more }.OfType<string>(), FooterText()]);
        return new EmailMessage(to, toName, $"Você tem {notices.Count} avisos sem ler", html, text);
    }

    private string Footer() => string.Concat(
        EmailLayout.Muted(Why),
        $"""<p style="font-size:13px;color:#6b7280"><a href="{EmailLayout.Encode(SettingsLink)}" style="color:#6b7280">Escolher quais avisos chegam por e-mail</a></p>""");

    private string FooterText() => $"{Why}\nEscolher quais avisos chegam por e-mail: {SettingsLink}";

    private static string Why => "Você recebe este e-mail quando um aviso fica um tempo sem ser aberto. Avisos seguidos vêm juntos.";

    private string SettingsLink => _app.LinkTo(emailOptions.Value.SettingsPath);
}

/// <summary>
/// Manda, num e-mail só, os avisos de uma pessoa que ficaram sem ler, e marca cada um como enviado. Não
/// manda os de tópicos cujo e-mail a pessoa desligou, nem nada para quem saiu da empresa ou teve a conta
/// desativada. Quem chama já travou os avisos no escopo da empresa e grava depois; se o envio falhar,
/// nada é marcado e a próxima passada tenta de novo.
/// </summary>
internal sealed class NotificationEmailDigest(
    IIdentityDbContext identity,
    INotificationKinds kinds,
    NotificationPreferenceReader preferences,
    NotificationResponder responder,
    NotificationEmails emails,
    IEmailSender sender,
    TimeProvider timeProvider)
{
    public async Task SendAsync(Guid recipientId, IReadOnlyList<Notification> pending, CancellationToken cancellationToken)
    {
        if (pending.Count == 0)
        {
            return;
        }

        var recipient = await identity.Users
            .Where(user => user.Id == recipientId && user.IsActive)
            .Select(user => new { user.Email, user.Name })
            .FirstOrDefaultAsync(cancellationToken);
        var isMember = await identity.Memberships.AnyAsync(membership => membership.UserId == recipientId, cancellationToken);

        var wanted = new List<Notification>();
        if (recipient is not null && isMember)
        {
            foreach (var notification in pending)
            {
                if (kinds.Find(notification.Kind) is { } kind
                    && await preferences.WantsAsync(recipientId, kind, NotificationChannels.Email, cancellationToken))
                {
                    wanted.Add(notification);
                }
            }
        }

        foreach (var notification in pending.Except(wanted))
        {
            notification.SkipEmail();
        }

        if (wanted.Count == 0)
        {
            return;
        }

        // Só o que o app ainda sabe escrever: um alvo apagado no meio do caminho não vira e-mail.
        var ordered = wanted.OrderByDescending(notification => notification.LastOccurredAt).ToList();
        var notices = (await responder.RespondAsync(ordered, cancellationToken))
            .Select(notice => new RenderedNotification(notice.Title, notice.Body, notice.Path))
            .ToList();

        if (notices.Count > 0)
        {
            var tenantId = pending[0].TenantId;
            var companyName = await identity.Tenants
                .Where(tenant => tenant.Id == tenantId)
                .Select(tenant => tenant.Name)
                .FirstAsync(cancellationToken);

            await sender.SendAsync(emails.Notices(recipient!.Email, recipient.Name, companyName, notices), cancellationToken);
        }

        var now = timeProvider.GetUtcNow();
        foreach (var notification in wanted)
        {
            notification.MarkEmailed(now);
        }
    }
}

/// <summary>
/// Acha quem tem aviso sem ler cujo e-mail venceu (de todas as empresas) e manda um e-mail por pessoa, com
/// todos os avisos dela que esperam a vez. Cada pessoa é tratada no escopo da empresa, com os avisos
/// travados (SKIP LOCKED): duas instâncias não mandam o mesmo e-mail.
/// </summary>
internal sealed partial class NotificationEmailSweep<TContext>(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<NotificationEmailSweep<TContext>> logger)
    where TContext : DbContext, INotificationsDbContext
{
    /// <summary>Pessoas por passada; com mais, a passada seguinte vem logo.</summary>
    public const int BatchSize = 50;

    /// <summary>Um e-mail que não saiu em um dia não sai mais: chegaria fora de hora.</summary>
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromDays(1);

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var giveUp = now - GiveUpAfter;
        List<DueRecipient> due;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TContext>();

            // Sem empresa no escopo: a fila é de todas, e cada pessoa é tratada no escopo da empresa dela.
            await db.Notifications
                .IgnoreQueryFilters([QueryFilters.Tenant])
                .Where(notification => notification.EmailDueAt < giveUp)
                .ExecuteUpdateAsync(setters => setters.SetProperty(notification => notification.EmailDueAt, (DateTimeOffset?)null), cancellationToken);

            due = await db.Notifications
                .IgnoreQueryFilters([QueryFilters.Tenant])
                .Where(notification => notification.EmailDueAt <= now)
                .GroupBy(notification => new { notification.TenantId, notification.RecipientId })
                .OrderBy(group => group.Min(notification => notification.EmailDueAt))
                .Take(BatchSize)
                .Select(group => new DueRecipient(group.Key.TenantId, group.Key.RecipientId))
                .ToListAsync(cancellationToken);
        }

        foreach (var recipient in due)
        {
            await SendAsync(recipient, cancellationToken);
        }

        return due.Count;
    }

    private async Task SendAsync(DueRecipient due, CancellationToken cancellationToken)
    {
        using var work = WorkTelemetry.Start(logger, "foundation.notification.email", kind: ActivityKind.Producer)
            .With(TelemetryTags.TenantId, due.TenantId)
            .With(TelemetryTags.UserId, due.RecipientId);

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(due.TenantId);
            var db = scope.ServiceProvider.GetRequiredService<TContext>();

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            // Sem compor nada sobre o SQL: o FOR UPDATE tem de ficar na consulta de fora.
            var pending = await db.Notifications
                .FromSql($"""
                    SELECT * FROM notifications
                    WHERE tenant_id = {due.TenantId} AND recipient_id = {due.RecipientId} AND email_due_at IS NOT NULL
                    FOR UPDATE SKIP LOCKED
                    """)
                .IgnoreQueryFilters([QueryFilters.Tenant])
                .ToListAsync(cancellationToken);

            await scope.ServiceProvider.GetRequiredService<NotificationEmailDigest>().SendAsync(due.RecipientId, pending, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            work.With("foundation.notification.count", pending.Count).Succeeded();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // O provedor de e-mail fora do ar, por exemplo: os avisos continuam na fila e a próxima passada tenta de novo.
            work.Retrying("notification.email_failed", exception);
            LogSendFailed(exception, due.RecipientId);
        }
    }

    private sealed record DueRecipient(Guid TenantId, Guid RecipientId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha ao mandar o e-mail de avisos para {RecipientId}")]
    private partial void LogSendFailed(Exception exception, Guid recipientId);
}

/// <summary>Roda a varredura de tempos em tempos (respeitando <c>Notifications:Email:Enabled</c>).</summary>
internal sealed partial class NotificationEmailSweepService<TContext>(
    NotificationEmailSweep<TContext> sweep,
    IOptions<NotificationEmailOptions> options,
    TimeProvider timeProvider,
    ILogger<NotificationEmailSweepService<TContext>> logger) : BackgroundService
    where TContext : DbContext, INotificationsDbContext
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.Value.SweepInterval, timeProvider);
        try
        {
            do
            {
                try
                {
                    // Lote cheio: provavelmente há mais gente na fila, e a passada seguinte vem sem esperar.
                    while (await sweep.RunAsync(stoppingToken) >= NotificationEmailSweep<TContext>.BatchSize)
                    {
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogFailed(exception);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Encerramento normal da aplicação.
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha na passada dos e-mails de avisos")]
    private partial void LogFailed(Exception exception);
}
