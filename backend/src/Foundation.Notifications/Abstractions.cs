using Microsoft.EntityFrameworkCore;

namespace Foundation.Notifications;

/// <summary>
/// O que os avisos leem e gravam no banco do app. O contexto do app implementa (as tabelas entram no
/// modelo com <see cref="NotificationsModelBuilderExtensions.AddFoundationNotifications"/>). Avisos e
/// preferências são da empresa (filtro automático).
/// </summary>
public interface INotificationsDbContext
{
    DbSet<Notification> Notifications { get; }

    DbSet<NotificationPreference> NotificationPreferences { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Um aviso escrito para a pessoa, do jeito que a tela e o e-mail mostram.</summary>
/// <param name="Title">A frase principal ("Ana passou a tarefa T-123 para você").</param>
/// <param name="Body">Um complemento curto (o trecho do comentário); nulo quando não há.</param>
/// <param name="Path">Para onde o aviso leva, relativo ao front do app (<c>/t/123?comment=9</c>).</param>
public sealed record RenderedNotification(string Title, string? Body, string Path);

/// <summary>
/// O app escreve os avisos dele: dado o tipo, o alvo e quem fez, o texto e o caminho. Recebe vários de
/// uma vez para buscar o que precisa em lote. Texto em português, pronto para mostrar; sem dado que a
/// pessoa não possa ver. Um aviso que o app não sabe mais escrever (o alvo sumiu) volta nulo e some da lista.
/// </summary>
public interface INotificationRenderer
{
    Task<IReadOnlyDictionary<Guid, RenderedNotification>> RenderAsync(
        IReadOnlyList<NotificationToRender> notifications,
        CancellationToken cancellationToken);
}

/// <summary>O que o app precisa para escrever um aviso.</summary>
/// <param name="ActorName">O nome de quem causou o motivo mais forte, já buscado pela plataforma.</param>
public sealed record NotificationToRender(
    Guid Id,
    string Kind,
    string Target,
    string? Anchor,
    Guid? ActorId,
    string? ActorName,
    int Count);

/// <summary>Um pedido de aviso, feito pelo app quando algo acontece (normalmente num handler de evento de domínio).</summary>
/// <param name="Kind">Um tipo registrado.</param>
/// <param name="Target">A referência do que aconteceu: <c>&lt;app&gt;/&lt;tipo&gt;/&lt;id&gt;</c>.</param>
/// <param name="Recipients">Quem recebe (o <c>User.Id</c> do app). Quem fez é tirado sozinho.</param>
/// <param name="ActorId">Quem fez; nulo quando foi o sistema.</param>
/// <param name="Anchor">Um ponto dentro do alvo (o comentário), para o link abrir nele.</param>
public sealed record NotificationRequest(
    string Kind,
    string Target,
    IReadOnlyCollection<Guid> Recipients,
    Guid? ActorId,
    string? Anchor = null);

/// <summary>Cria, junta e retira avisos, com as regras da plataforma. Grava na transação do contexto do app.</summary>
public interface INotifier
{
    /// <summary>
    /// Avisa cada destinatário, na empresa do escopo. Quem fez e quem não é mais membro ativo ficam de fora.
    /// Com aviso não lido sobre o mesmo alvo, o motivo entra nele. Grava com <c>SaveChanges</c> do app.
    /// </summary>
    /// <returns>Os avisos criados ou somados.</returns>
    Task<IReadOnlyList<Notification>> NotifyAsync(NotificationRequest request, CancellationToken cancellationToken);

    /// <summary>A pessoa abriu o alvo: os avisos dela sobre ele ficam lidos e os e-mails pendentes não saem.</summary>
    Task MarkTargetReadAsync(Guid recipientId, string target, CancellationToken cancellationToken);

    /// <summary>
    /// Retira os avisos ainda não lidos de um alvo (a tarefa foi passada para outra pessoa, a menção foi
    /// apagada), de todos ou de alguns destinatários e tipos.
    /// </summary>
    Task WithdrawAsync(string target, IReadOnlyCollection<Guid>? recipients, IReadOnlyCollection<string>? kinds, CancellationToken cancellationToken);

    /// <summary>O alvo deixou de existir: todos os avisos dele somem.</summary>
    Task RemoveForTargetAsync(string target, CancellationToken cancellationToken);
}
