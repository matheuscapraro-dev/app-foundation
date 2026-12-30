using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Messaging;

/// <summary>Uma mensagem já processada por um consumidor. A chave (consumidor, id) é o que impede o efeito duplicado.</summary>
public sealed class InboxEntry
{
    public const int MaxConsumerLength = 100;
    public const int MaxTextLength = 300;

    private InboxEntry()
    {
    }

    public string Consumer { get; private set; } = null!;

    public Guid MessageId { get; private set; }

    public string Type { get; private set; } = null!;

    public DateTimeOffset ReceivedAt { get; private set; }

    /// <summary>O assunto em que a mensagem chegou.</summary>
    public string? Subject { get; private set; }

    /// <summary>Quem publicou (<c>foundation://sample</c>).</summary>
    public string? Source { get; private set; }

    /// <summary>A hora do evento no produtor (o <c>time</c> do envelope).</summary>
    public DateTimeOffset? EventTime { get; private set; }

    /// <summary>A entidade do evento (<c>contact/0192…</c>), para achar tudo o que aconteceu com ela.</summary>
    public string? Entity { get; private set; }

    public Guid? CorrelationId { get; private set; }

    public Guid? TenantId { get; private set; }

    internal static InboxEntry For(ReceivedEvent message, DateTimeOffset now) => new()
    {
        Consumer = message.Consumer,
        MessageId = message.Message.Id,
        Type = message.Message.Type,
        ReceivedAt = now,
        Subject = Truncate(message.Subject),
        Source = Truncate(message.Message.Source),
        EventTime = message.Message.Time,
        Entity = Truncate(message.Message.Subject),
        CorrelationId = message.Message.CorrelationId,
        TenantId = message.Message.TenantId,
    };

    private static string? Truncate(string? value) => value is { Length: > MaxTextLength } ? value[..MaxTextLength] : value;
}

/// <summary>
/// Uma mensagem a publicar, gravada na mesma transação da mudança que a originou. O despachante publica
/// e marca; enquanto não publicar, tenta de novo. É o que garante "mudou no banco, avisou o barramento".
/// </summary>
public sealed class OutboxEntry
{
    public const int MaxSubjectLength = 300;
    public const int MaxErrorLength = 1000;

    private OutboxEntry()
    {
    }

    /// <summary>O id da mensagem (UUID v7, ordenável): também é a chave de deduplicação no barramento.</summary>
    public Guid Id { get; private set; }

    public string Subject { get; private set; } = null!;

    public string Type { get; private set; } = null!;

    /// <summary>O envelope CloudEvents inteiro, em JSON.</summary>
    public string Payload { get; private set; } = null!;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>Até quando uma instância do despachante está publicando esta mensagem.</summary>
    public DateTimeOffset? LeaseUntil { get; private set; }

    public string? LastError { get; private set; }

    /// <summary>A correlação do processo (a mesma do pedido de origem), para achar o resultado a partir dele.</summary>
    public Guid? CorrelationId { get; private set; }

    /// <summary>A empresa dona do evento (o <c>tenantid</c> do envelope): a tela de operação de um app multiempresa filtra por ela.</summary>
    public Guid? TenantId { get; private set; }

    /// <summary>A entidade do evento (<c>contact/0192…</c>, o <c>subject</c> do envelope), para achar tudo o que saiu sobre ela.</summary>
    public string? Entity { get; private set; }

    /// <summary>O stream que gravou a mensagem, depois de publicada.</summary>
    public string? Stream { get; private set; }

    /// <summary>
    /// A posição da mensagem no stream, depois de publicada. Comparada ao ponto de confirmação de cada
    /// consumidor, responde "quem já leu" sem abrir a mensagem.
    /// </summary>
    public long? Sequence { get; private set; }

    internal static OutboxEntry For(CloudEvent message, string subject, DateTimeOffset now) => new()
    {
        Id = message.Id,
        Subject = subject,
        Type = message.Type,
        Payload = System.Text.Encoding.UTF8.GetString(message.ToJsonBytes()),
        CreatedAt = now,
        NextAttemptAt = now,
        CorrelationId = message.CorrelationId,
        TenantId = message.TenantId,
        Entity = message.Subject is { Length: > InboxEntry.MaxTextLength } entity ? entity[..InboxEntry.MaxTextLength] : message.Subject,
    };
}

public static class MessagingPersistence
{
    public const string InboxTable = "messaging_inbox";
    public const string OutboxTable = "messaging_outbox";

    /// <summary>
    /// As tabelas da outbox e da inbox no banco do app (gere uma migration depois de chamar). Colunas com
    /// nome explícito: o mesmo esquema com ou sem a convenção de nomes do app.
    /// </summary>
    public static ModelBuilder AddMessagingTables(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<InboxEntry>(Inbox);
        modelBuilder.Entity<OutboxEntry>(Outbox);
        return modelBuilder;
    }

    /// <summary>
    /// Marca a mensagem como processada por este consumidor, no mesmo <c>SaveChanges</c> do efeito dela.
    /// </summary>
    /// <returns>Falso se ela já tinha sido processada: o handler responde <see cref="HandleResult.Done"/> sem fazer nada.</returns>
    public static async Task<bool> TryClaimInboxAsync(this DbContext db, ReceivedEvent message, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(message);
        var seen = await db.Set<InboxEntry>().AnyAsync(
            entry => entry.Consumer == message.Consumer && entry.MessageId == message.Message.Id,
            cancellationToken);
        if (seen)
        {
            return false;
        }

        db.Set<InboxEntry>().Add(InboxEntry.For(message, timeProvider.GetUtcNow()));
        return true;
    }

    /// <summary>
    /// Duas instâncias processaram a mesma mensagem ao mesmo tempo: a segunda bate no índice da inbox. O
    /// efeito dela não foi gravado (mesma transação), então é só confirmar.
    /// </summary>
    public static bool IsDuplicateInboxInsert(DbUpdateException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.Entries.Any(entry => entry.Entity is InboxEntry)
            && exception.InnerException is DbException { SqlState: "23505" };
    }

    /// <summary>
    /// Acrescenta a mensagem à outbox; quem chama grava junto com a mudança. Confere o contrato aqui, para
    /// o erro aparecer na operação que o causou e não depois, no despachante.
    /// </summary>
    /// <exception cref="ContractViolationException">A mensagem não segue o contrato.</exception>
    public static void AddToOutbox(this DbContext db, CloudEvent message, string subject, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        var violations = Foundation.Contracts.ContractSchemas.Validate(message.ToJsonElement());
        if (violations.Count > 0)
        {
            throw new ContractViolationException(message.Type, violations);
        }

        db.Set<OutboxEntry>().Add(OutboxEntry.For(message, subject, timeProvider.GetUtcNow()));
        MessagingTelemetry.Recorded.Add(1, MessagingTelemetry.Tag(MessagingTelemetry.Tags.Type, message.Type));
    }

    private static void Inbox(EntityTypeBuilder<InboxEntry> builder)
    {
        builder.ToTable(InboxTable);
        builder.HasKey(entry => new { entry.Consumer, entry.MessageId });
        builder.Property(entry => entry.Consumer).HasColumnName("consumer").HasMaxLength(InboxEntry.MaxConsumerLength);
        builder.Property(entry => entry.MessageId).HasColumnName("message_id");
        builder.Property(entry => entry.Type).HasColumnName("type").HasMaxLength(200);
        builder.Property(entry => entry.ReceivedAt).HasColumnName("received_at");
        builder.Property(entry => entry.Subject).HasColumnName("subject").HasMaxLength(InboxEntry.MaxTextLength);
        builder.Property(entry => entry.Source).HasColumnName("source").HasMaxLength(InboxEntry.MaxTextLength);
        builder.Property(entry => entry.EventTime).HasColumnName("event_time");
        builder.Property(entry => entry.Entity).HasColumnName("entity").HasMaxLength(InboxEntry.MaxTextLength);
        builder.Property(entry => entry.CorrelationId).HasColumnName("correlation_id");
        builder.Property(entry => entry.TenantId).HasColumnName("tenant_id");
        builder.HasIndex(entry => entry.ReceivedAt).HasDatabaseName("ix_messaging_inbox_received_at");
        builder.HasIndex(entry => entry.MessageId).HasDatabaseName("ix_messaging_inbox_message_id");
        builder.HasIndex(entry => entry.CorrelationId).HasDatabaseName("ix_messaging_inbox_correlation_id");
        builder.HasIndex(entry => entry.Entity).HasDatabaseName("ix_messaging_inbox_entity");
    }

    private static void Outbox(EntityTypeBuilder<OutboxEntry> builder)
    {
        builder.ToTable(OutboxTable);
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entry => entry.Subject).HasColumnName("subject").HasMaxLength(OutboxEntry.MaxSubjectLength);
        builder.Property(entry => entry.Type).HasColumnName("type").HasMaxLength(200);
        builder.Property(entry => entry.Payload).HasColumnName("payload");
        builder.Property(entry => entry.CreatedAt).HasColumnName("created_at");
        builder.Property(entry => entry.PublishedAt).HasColumnName("published_at");
        builder.Property(entry => entry.Attempts).HasColumnName("attempts");
        builder.Property(entry => entry.NextAttemptAt).HasColumnName("next_attempt_at");
        builder.Property(entry => entry.LeaseUntil).HasColumnName("lease_until");
        builder.Property(entry => entry.LastError).HasColumnName("last_error").HasMaxLength(OutboxEntry.MaxErrorLength);
        builder.Property(entry => entry.CorrelationId).HasColumnName("correlation_id");
        builder.Property(entry => entry.TenantId).HasColumnName("tenant_id");
        builder.Property(entry => entry.Entity).HasColumnName("entity").HasMaxLength(InboxEntry.MaxTextLength);
        builder.Property(entry => entry.Stream).HasColumnName("stream").HasMaxLength(64);
        builder.Property(entry => entry.Sequence).HasColumnName("sequence");
        builder.HasIndex(entry => entry.CorrelationId).HasDatabaseName("ix_messaging_outbox_correlation_id");
        builder.HasIndex(entry => entry.Subject).HasDatabaseName("ix_messaging_outbox_subject");
        builder.HasIndex(entry => entry.Entity).HasDatabaseName("ix_messaging_outbox_entity");

        // A tela de operação lista o que uma empresa publicou, do mais novo para o mais antigo.
        builder.HasIndex(entry => new { entry.TenantId, entry.CreatedAt }).HasDatabaseName("ix_messaging_outbox_tenant_created_at");

        // O despachante procura os pendentes vencidos, na ordem em que foram criados.
        builder.HasIndex(entry => new { entry.NextAttemptAt, entry.CreatedAt })
            .HasDatabaseName("ix_messaging_outbox_pending")
            .HasFilter("published_at IS NULL");
        builder.HasIndex(entry => entry.PublishedAt).HasDatabaseName("ix_messaging_outbox_published_at");
    }
}
