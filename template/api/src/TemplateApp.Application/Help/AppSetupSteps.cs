using Microsoft.EntityFrameworkCore;
using TemplateApp.Application.Abstractions;
using TemplateApp.Domain.Identity;
using Foundation.Help;

namespace TemplateApp.Application.Help;

// Os primeiros passos da ajuda: o que falta para usar o app inteiro. Pronto ou não sai dos dados (nunca
// de um clique na ajuda), então o passo feito por outro caminho também conta. Passo novo é uma classe
// aqui, registrada em DependencyInjection (AddSetupStep) na ordem em que aparece.

/// <summary>A empresa tem mais alguém além de quem criou.</summary>
internal sealed class TeamSetupStep(IAppDbContext db) : ISetupStep
{
    public string Id => "team";
    public SetupScope Scope => SetupScope.Company;
    public string Title => "Convidar a equipe";
    public string Description => "Cada pessoa entra com a própria conta e um papel que diz o que ela pode fazer.";
    public string Href => "/team";
    public string? Permission => Permissions.UsersManage;

    public async Task<bool> IsDoneAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Memberships.CountAsync(cancellationToken) > 1;
}

/// <summary>A empresa criou as etiquetas dela.</summary>
internal sealed class LabelsSetupStep(IAppDbContext db) : ISetupStep
{
    public string Id => "labels";
    public SetupScope Scope => SetupScope.Company;
    public string Title => "Criar as etiquetas da empresa";
    public string Description => "Etiquetas marcam com cor o que a equipe acompanha e viram filtro das listas.";
    public string Href => "/settings/labels";
    public string? Permission => Permissions.SettingsManage;

    public Task<bool> IsDoneAsync(Guid userId, CancellationToken cancellationToken) => db.Labels.AnyAsync(cancellationToken);
}
