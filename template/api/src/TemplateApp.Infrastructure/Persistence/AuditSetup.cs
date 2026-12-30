using Microsoft.Extensions.DependencyInjection;
using TemplateApp.Domain.Identity;
using Foundation.Audit;
using Foundation.Files;
using Foundation.Notes;

namespace TemplateApp.Infrastructure.Persistence;

/// <summary>
/// A auditoria de mudanças do app (pacote da plataforma, ADR 0012 de lá): tudo o que é gravado entra na trilha
/// sozinho. Aqui fica só o que é do app: o nome estável de cada registro (<c>AuditNames</c>), o rótulo que a
/// pessoa reconhece, o que é parte de quê e o que não é mudança de ninguém. A receita está em
/// <c>docs/arquitetura.md</c>.
/// </summary>
internal static class AuditSetup
{
    public static IServiceCollection AddAppAudit(this IServiceCollection services)
    {
        services.AddFoundationAudit<AppDbContext>(audit =>
        {
            audit.ReadPermission = Permissions.AuditRead;

            // As notas da equipe; o anexo mostra também o tamanho e a assinatura do arquivo.
            audit.Entity<StoredFile>().Facts(file => file.Size, file => file.Sha256);
            audit.Entity<Note>().Label(note => note.Body);
            audit.Entity<NoteAttachment>().PartOf<Note>(attachment => attachment.NoteId).LabelFrom(attachment => attachment.FileId);
        });

        // O que foi tirado por engano volta pela linha da exclusão, com a permissão de quem tira.
        services.AddAuditRestore<Note>(Permissions.AppUse, (provider, id, cancellationToken) => provider.GetRequiredService<NoteEditor>().RestoreAsync(id, cancellationToken));
        return services;
    }
}
