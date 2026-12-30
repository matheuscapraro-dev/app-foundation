using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Foundation.Domain;

namespace Foundation.Persistence;

/// <summary>
/// Evento de domínio aguardando entrega. Gravado na mesma transação da mudança que o gerou
/// (<see cref="DomainEventOutboxInterceptor"/>) e entregue por <see cref="DomainEventOutboxProcessor{TContext}"/>.
/// </summary>
[NotAudited]
public sealed class OutboxMessage
{
    public const string TableName = "outbox_messages";
    public const int MaxTypeLength = 200;
    public const int MaxErrorLength = 2000;

    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(5);

    internal OutboxMessage(string type, string content, Guid? tenantId, DateTimeOffset occurredAt, string? traceParent, string? actor = null)
    {
        Actor = actor;
        Id = Guid.CreateVersion7();
        Type = type;
        Content = content;
        TenantId = tenantId;
        OccurredAt = occurredAt;
        TraceParent = traceParent;
    }

    public Guid Id { get; private set; }

    public Guid? TenantId { get; private set; }

    /// <summary>Nome estável do evento (<c>[DomainEvent("nome")]</c>).</summary>
    public string Type { get; private set; }

    public string Content { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public int Attempts { get; private set; }

    public string? Error { get; private set; }

    public DateTimeOffset? NextAttemptAt { get; private set; }

    /// <summary>Contexto de trace da requisição de origem, para o processamento aparecer no mesmo trace.</summary>
    public string? TraceParent { get; private set; }

    /// <summary>
    /// Quem causou o evento (<see cref="Application.ActorStamp"/> em JSON), para quem o trata agir em
    /// nome dele; nulo em trabalho do sistema e nas linhas de antes desta coluna.
    /// </summary>
    public string? Actor { get; private set; }

    internal void MarkProcessed(DateTimeOffset now)
    {
        ProcessedAt = now;
        Error = null;
        NextAttemptAt = null;
    }

    /// <summary>Agenda nova tentativa com espera exponencial (2s, 4s, 8s... até 5 min).</summary>
    internal void MarkFailed(string error, DateTimeOffset now)
    {
        Attempts++;
        Error = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;

        var backoff = TimeSpan.FromSeconds(Math.Pow(2, Math.Min(Attempts, 16)));
        NextAttemptAt = now + (backoff < MaxBackoff ? backoff : MaxBackoff);
    }
}

internal static class OutboxJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}

/// <summary>
/// Nomes de tabela e colunas explícitos: o processador lê com SQL próprio (FOR UPDATE SKIP LOCKED),
/// então o esquema não pode depender da convenção de nomes do app.
/// </summary>
internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable(OutboxMessage.TableName);
        builder.HasKey(message => message.Id);
        builder.Property(message => message.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(message => message.TenantId).HasColumnName("tenant_id");
        builder.Property(message => message.Type).HasColumnName("type").HasMaxLength(OutboxMessage.MaxTypeLength);
        builder.Property(message => message.Content).HasColumnName("content").HasColumnType("jsonb");
        builder.Property(message => message.OccurredAt).HasColumnName("occurred_at");
        builder.Property(message => message.ProcessedAt).HasColumnName("processed_at");
        builder.Property(message => message.Attempts).HasColumnName("attempts");
        builder.Property(message => message.Error).HasColumnName("error").HasMaxLength(OutboxMessage.MaxErrorLength);
        builder.Property(message => message.NextAttemptAt).HasColumnName("next_attempt_at");
        builder.Property(message => message.TraceParent).HasColumnName("trace_parent").HasMaxLength(64);
        builder.Property(message => message.Actor).HasColumnName("actor").HasColumnType("jsonb");

        // Índice parcial: só as pendentes, que são o que o processador lê.
        builder.HasIndex(message => message.OccurredAt)
            .HasFilter("processed_at IS NULL")
            .HasDatabaseName("ix_outbox_messages_pending");
    }
}
