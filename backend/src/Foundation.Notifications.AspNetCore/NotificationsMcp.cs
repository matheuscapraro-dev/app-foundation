using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace Foundation.Notifications.AspNetCore;

/// <summary>Os avisos da pessoa no <c>/mcp</c> do app.</summary>
public static class NotificationsMcpExtensions
{
    /// <summary>
    /// Soma ao <c>/mcp</c> do app a leitura dos avisos de quem pede (<c>notifications_summary</c>): é o
    /// que deixa o Assistente mostrar, num lugar só, quantos avisos a pessoa tem sem ler em cada app. Como nas
    /// rotas da central, basta estar numa empresa; cada pessoa só alcança os próprios avisos.
    /// </summary>
    public static IMcpServerBuilder WithFoundationNotifications(this IMcpServerBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.WithTools<NotificationTools>(Foundation.Mcp.McpServer.JsonOptions);
    }
}

/// <summary>A central de avisos para agentes: só leitura, o mesmo resumo do sino.</summary>
[McpServerToolType]
internal sealed class NotificationTools(NotificationCenter center)
{
    [McpServerTool(Name = "notifications_summary", Title = "Avisos sem ler", ReadOnly = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Quantos avisos deste app a pessoa que pede tem sem ler (unread), quantos chegaram depois da última vez que ela abriu a lista (unseen) e os sem ler por tópico (unreadByTopic). Só conta; para ler os avisos, a pessoa abre o app.")]
    public Task<NotificationSummaryResponse> GetSummaryAsync(CancellationToken cancellationToken = default) =>
        center.SummaryAsync(cancellationToken);
}
