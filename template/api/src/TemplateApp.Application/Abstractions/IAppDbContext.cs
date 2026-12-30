using Microsoft.EntityFrameworkCore;
using TemplateApp.Domain.Tenancy;
using Foundation.Help;
using Foundation.Labels;
using Foundation.Notes;
using Foundation.Views;

namespace TemplateApp.Application.Abstractions;

/// <summary>
/// Porta de persistência da camada de aplicação. Entidades <c>ITenantOwned</c> já vêm filtradas
/// pela empresa do contexto; para ignorar o filtro use <c>IgnoreQueryFilters([QueryFilters.Tenant])</c>
/// de forma explícita. Tabela nova do app entra aqui como <c>DbSet</c>. A identidade, os avisos, os arquivos, as
/// notas, as etiquetas, as visões salvas, a ajuda e o cérebro (tabelas da plataforma) vêm das interfaces da plataforma.
/// </summary>
public interface IAppDbContext : INotesDbContext, ILabelsDbContext, IViewsDbContext, IHelpDbContext
{
    new DbSet<Tenant> Tenants { get; }

    new Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
