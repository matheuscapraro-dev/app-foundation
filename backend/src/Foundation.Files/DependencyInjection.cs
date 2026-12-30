using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Foundation.Application;

namespace Foundation.Files;

/// <summary>
/// Ligação dos arquivos no app. O contexto do app implementa <see cref="IFilesDbContext"/> (tabela com
/// <see cref="FilesModelBuilderExtensions.AddFoundationFiles"/>), o app registra os usos enviados pela tela
/// (<see cref="AddFilePolicy"/>) e quem usa os arquivos (<see cref="AddStoredFileUsage{TUsage}"/>), e inclui
/// <c>typeof(StoredFile).Assembly</c> nos assemblies de <c>AddDomainEventOutbox</c>. O storage
/// (<c>IBlobStore</c> e <c>IBlobUrlSigner</c>) vem do <c>Foundation.Storage</c>.
/// </summary>
public static class FilesDependencyInjection
{
    /// <summary>
    /// O ciclo do arquivo (<see cref="FileUploads"/>: reservar, confirmar, copiar, link de download), as
    /// regras registradas, a chave padrão no storage e a saída dos bytes quando o registro sai.
    /// Opções na seção <see cref="FilesOptions.SectionName"/>.
    /// </summary>
    public static IServiceCollection AddFoundationFiles<TContext>(this IServiceCollection services)
        where TContext : DbContext, IFilesDbContext
    {
        services.AddOptions<FilesOptions>()
            .BindConfiguration(FilesOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<IFilesDbContext>(provider => provider.GetRequiredService<TContext>());
        services.TryAddSingleton<IFilePolicies>(provider => new FilePolicyRegistry(provider.GetServices<FilePolicy>()));
        services.TryAddSingleton<IFileKeyLayout, FlatFileKeyLayout>();
        services.TryAddScoped<FileUploads>();
        services.AddScoped<IDomainEventHandler<FileDeleted>, StoredFileCleaner>();
        return services;
    }

    /// <summary>Um uso de arquivo enviado pela tela: a limpeza apaga o arquivo dele que ficou sem uso.</summary>
    public static IServiceCollection AddFilePolicy(this IServiceCollection services, FilePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        services.AddSingleton(policy);
        return services;
    }

    /// <summary>Quem usa arquivos (ver <see cref="IStoredFileUsage"/>).</summary>
    public static IServiceCollection AddStoredFileUsage<TUsage>(this IServiceCollection services)
        where TUsage : class, IStoredFileUsage
    {
        services.AddScoped<IStoredFileUsage, TUsage>();
        return services;
    }

    /// <summary>A limpeza de tempos em tempos (a cada 15 minutos). Ligue num processo só (o worker).</summary>
    public static IServiceCollection AddFoundationFileJanitor<TContext>(this IServiceCollection services)
        where TContext : DbContext, IFilesDbContext
    {
        services.TryAddScoped<FileJanitor<TContext>>();
        services.AddHostedService<FileJanitorService<TContext>>();
        return services;
    }
}
