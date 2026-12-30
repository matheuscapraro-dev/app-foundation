using Microsoft.EntityFrameworkCore;
using Foundation.Identity;
using Foundation.Storage;

namespace Foundation.Files;

public static class FilesModelBuilderExtensions
{
    /// <summary>
    /// A tabela dos arquivos (<c>stored_files</c>) no modelo do app, com chave para a empresa
    /// <typeparamref name="TTenant"/> e para quem enviou. A migration é gerada no app; o filtro de empresa
    /// vem do <c>PlatformDbContext</c>.
    /// </summary>
    public static ModelBuilder AddFoundationFiles<TTenant>(this ModelBuilder modelBuilder)
        where TTenant : TenantBase
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<StoredFile>(builder =>
        {
            builder.ToTable("stored_files");
            builder.Property(file => file.Purpose).HasMaxLength(StoredFile.MaxPurposeLength);
            builder.Property(file => file.Key).HasMaxLength(BlobKey.MaxLength);
            builder.Property(file => file.FileName).HasMaxLength(StoredFile.MaxFileNameLength);
            builder.Property(file => file.ContentType).HasMaxLength(StoredFile.MaxContentTypeLength);
            builder.Property(file => file.Sha256).HasMaxLength(64);
            builder.Property(file => file.Status).HasConversion<string>().HasMaxLength(10);

            builder.HasIndex(file => file.Key).IsUnique();

            // A cota soma os arquivos da empresa por estado.
            builder.HasIndex(file => new { file.TenantId, file.Status }).IncludeProperties(file => file.Size);

            // A limpeza procura envios vencidos e recusados, em todas as empresas.
            builder.HasIndex(file => new { file.Status, file.PendingUntil });

            builder.HasOne<TTenant>().WithMany().HasForeignKey(file => file.TenantId).OnDelete(DeleteBehavior.Cascade);

            // Quem enviou pode sair: o arquivo fica, sem autor.
            builder.HasOne<User>().WithMany().HasForeignKey(file => file.UploadedBy).OnDelete(DeleteBehavior.SetNull);
        });

        return modelBuilder;
    }
}
