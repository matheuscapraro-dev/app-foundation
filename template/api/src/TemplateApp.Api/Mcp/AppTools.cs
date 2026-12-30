using System.ComponentModel;
using Foundation.Identity;
using Mediator;
using ModelContextProtocol.Server;

namespace TemplateApp.Api.Mcp;

/// <summary>
/// As ferramentas do app para agentes. Cada uma é um adaptador fino sobre um caso de uso que a API REST
/// já usa: a regra, o filtro de empresa e a validação são os mesmos da tela. A saída é enxuta de
/// propósito (ids, nomes, números), porque cada campo custa tokens a quem chamou.
/// Ferramenta nova é um método aqui com <c>[McpServerTool]</c> que confere a permissão
/// (<c>Permissions.Has</c> com o papel de <c>ICurrentUser</c>) e chama o caso de uso pelo <c>ISender</c>.
/// </summary>
[McpServerToolType]
internal sealed class AppTools(ISender sender)
{
    [McpServerTool(Name = "team_list", Title = "Quem é da equipe", ReadOnly = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("As pessoas da equipe da empresa, com id e nome.")]
    public async Task<TeamList> ListTeamAsync(CancellationToken cancellationToken) =>
        new((await sender.Send(new ListTeam.Query(), cancellationToken)).Value);
}

internal sealed record TeamList(IReadOnlyList<TeamMemberResponse> Items);
