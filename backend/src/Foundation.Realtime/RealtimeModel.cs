using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Foundation.Domain;
using Foundation.Identity;

namespace Foundation.Realtime;

/// <summary>
/// Evento do stream das telas, guardado por tempo limitado para quem reconecta retomar de onde
/// parou. Só é gravado pelo <see cref="RealtimeStore{TContext}"/> (SQL direto, que numera e avisa de uma vez).
/// </summary>
[NotAudited]
internal sealed class StreamEvent
{
    public const int MaxTypeLength = 100;
    public const int MaxPermissionLength = 100;

    private StreamEvent()
    {
    }

    public Guid TenantId { get; private set; }

    /// <summary>Posição no stream da empresa: começa em 1 e sobe sem buracos.</summary>
    public long Seq { get; private set; }

    public string Type { get; private set; } = null!;

    public string Payload { get; private set; } = null!;

    public string? Permission { get; private set; }

    /// <summary>A única pessoa que recebe o evento; nulo = todos da empresa com a permissão.</summary>
    public Guid? RecipientId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }
}

/// <summary>
/// Último <c>seq</c> emitido para cada empresa. Fica fora de <see cref="StreamEvent"/> porque os
/// eventos antigos são apagados e a numeração não pode recomeçar.
/// </summary>
[NotAudited]
internal sealed class StreamCursor
{
    private StreamCursor()
    {
    }

    public Guid TenantId { get; private set; }

    public long LastSeq { get; private set; }
}

public static class RealtimeModelBuilderExtensions
{
    /// <summary>
    /// As tabelas do stream (<c>stream_events</c> e <c>stream_cursors</c>) no modelo do app, com chave
    /// estrangeira para a empresa <typeparamref name="TTenant"/>. A migration é gerada no app.
    /// </summary>
    public static ModelBuilder AddFoundationRealtime<TTenant>(this ModelBuilder modelBuilder)
        where TTenant : TenantBase
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<StreamEvent>(builder => ConfigureEvent<TTenant>(builder));
        modelBuilder.Entity<StreamCursor>(builder => ConfigureCursor<TTenant>(builder));
        return modelBuilder;
    }

    private static void ConfigureEvent<TTenant>(EntityTypeBuilder<StreamEvent> builder)
        where TTenant : TenantBase
    {
        builder.ToTable("stream_events");

        // A chave já serve à leitura do stream: "eventos da empresa depois do seq N, em ordem".
        builder.HasKey(streamEvent => new { streamEvent.TenantId, streamEvent.Seq });
        builder.Property(streamEvent => streamEvent.Seq).ValueGeneratedNever();
        builder.Property(streamEvent => streamEvent.Type).HasMaxLength(StreamEvent.MaxTypeLength);
        builder.Property(streamEvent => streamEvent.Payload).HasColumnType("jsonb");
        builder.Property(streamEvent => streamEvent.Permission).HasMaxLength(StreamEvent.MaxPermissionLength);

        // Para a limpeza periódica dos eventos antigos.
        builder.HasIndex(streamEvent => streamEvent.OccurredAt);

        builder.HasOne<TTenant>()
            .WithMany()
            .HasForeignKey(streamEvent => streamEvent.TenantId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    private static void ConfigureCursor<TTenant>(EntityTypeBuilder<StreamCursor> builder)
        where TTenant : TenantBase
    {
        builder.ToTable("stream_cursors");
        builder.HasKey(cursor => cursor.TenantId);
        builder.Property(cursor => cursor.TenantId).ValueGeneratedNever();

        builder.HasOne<TTenant>()
            .WithOne()
            .HasForeignKey<StreamCursor>(cursor => cursor.TenantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
