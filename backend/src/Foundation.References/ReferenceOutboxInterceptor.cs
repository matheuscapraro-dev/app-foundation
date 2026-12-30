using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Foundation.Contracts;
using Foundation.Contracts.Refs;
using Foundation.Application;
using Foundation.Domain;
using Foundation.Messaging;

namespace Foundation.References;

/// <summary>
/// Conta pelo barramento cada mudança de um registro citável, na mesma transação que a gravou: grava
/// <c>foundation.refs.entity.changed.v1</c> (ou <c>deleted</c>) na outbox, no assunto com o nome do app e
/// com a organização da empresa no envelope. Empresa ainda sem organização não publica (ninguém de fora
/// a reconheceria); a reconciliação de quem cita cobre o atraso. Ponha depois do interceptor que carimba
/// a empresa.
/// </summary>
public sealed class ReferenceOutboxInterceptor(IServiceProvider services) : SaveChangesInterceptor
{
    private static readonly Meter Meter = new("Foundation.References");
    private static readonly Counter<long> Recorded = Meter.CreateCounter<long>(
        "foundation.references.recorded", description: "Mudanças de registros citáveis gravadas na outbox.");
    private static readonly Counter<long> Skipped = Meter.CreateCounter<long>(
        "foundation.references.skipped", description: "Mudanças não contadas porque a empresa ainda não tem organização.");

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        // Descrever pode ler o banco: só pelo caminho assíncrono.
        if (Enabled() && Pending(eventData.Context).Any())
        {
            throw new InvalidOperationException("Mudança em registro citável precisa de SaveChangesAsync.");
        }

        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context && Enabled())
        {
            // Lista fechada antes de descrever: o descritor pode consultar o contexto, e a outbox acrescenta linhas.
            var pending = Pending(context).ToList();
            if (pending.Count > 0)
            {
                await RecordAsync(context, pending, cancellationToken);
            }
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private async Task RecordAsync(DbContext context, List<(EntityEntry Entry, IReferenceDescriptor Descriptor)> pending, CancellationToken cancellationToken)
    {
        var app = services.GetRequiredService<IOptions<MessagingOptions>>().Value;
        var organizations = services.GetRequiredService<ITenantOrganizations>();
        var time = services.GetService<TimeProvider>() ?? TimeProvider.System;
        var version = time.GetUtcNow().ToUnixTimeMilliseconds();

        foreach (var (entry, descriptor) in pending)
        {
            var entity = (AggregateRoot)entry.Entity;
            var tenantId = ((ITenantOwned)entity).TenantId;
            var tags = new KeyValuePair<string, object?>("foundation.reference.type", descriptor.Type);
            if (await organizations.OrganizationOfAsync(tenantId, cancellationToken) is not { } organizationId)
            {
                Skipped.Add(1, tags);
                continue;
            }

            var reference = EntityRef.Create(app.App, descriptor.Type, entity.Id).ToString();
            var gone = entry.State == EntityState.Deleted || descriptor.IsGone(entity);
            var message = gone
                ? CloudEvent.Create(app.Source, MessageTypes.RefsEntityDeletedV1, new EntityDeletedV1(reference, descriptor.Type, version), reference, tenantId, timeProvider: time)
                : CloudEvent.Create(app.Source, MessageTypes.RefsEntityChangedV1, Summary(reference, descriptor.Type, await descriptor.DescribeAsync(entity, cancellationToken), version), reference, tenantId, timeProvider: time);

            context.AddToOutbox(message with { OrganizationId = organizationId }, Subjects.For(message.Type, app.App), time);
            Recorded.Add(1, tags);
        }
    }

    /// <summary>O resumo nos limites do contrato: texto longo é cortado, nunca recusado (recusar desfaria a gravação).</summary>
    private static EntityChangedV1 Summary(string reference, string type, ReferenceView view, long version) => new(
        reference,
        type,
        Cut(view.Title, 300) is { Length: > 0 } title ? title : "(sem título)",
        Cut(view.Subtitle, 300),
        Cut(view.Status, 100),
        Cut(view.Url, 500)!,
        version);

    private static string? Cut(string? text, int length) =>
        text is null ? null : text.Trim() is var trimmed && trimmed.Length > length ? trimmed[..length] : text.Trim();

    private bool Enabled() => services.GetRequiredService<IOptions<ReferencesOptions>>().Value.Enabled;

    private IEnumerable<(EntityEntry Entry, IReferenceDescriptor Descriptor)> Pending(DbContext? context)
    {
        if (context is null)
        {
            return [];
        }

        var registry = services.GetRequiredService<ReferenceRegistry>();
        return context.ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(entry => (Entry: entry, Descriptor: registry.Find(entry.Entity.GetType())))
            .Where(pair => pair.Descriptor is not null)
            .Select(pair => (pair.Entry, pair.Descriptor!));
    }
}
