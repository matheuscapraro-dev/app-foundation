using Foundation.Notifications;

namespace Foundation.Assignment;

/// <summary>
/// O responsável de um registro mudou: pela regra ao chegar, por repasse ou porque alguém pegou.
/// </summary>
/// <param name="Target">A referência do registro: <c>&lt;app&gt;/&lt;tipo&gt;/&lt;id&gt;</c>.</param>
/// <param name="From">Quem era o responsável; nulo quando estava sem ninguém.</param>
/// <param name="To">Quem passou a ser; nulo quando voltou para a fila.</param>
/// <param name="ActorId">Quem fez; nulo quando foi a regra (o sistema).</param>
/// <param name="AssignedKind">O tipo de aviso "chegou para você" do app (registrado no app).</param>
/// <param name="TakenKind">
/// O tipo de aviso "saiu de você" do app, para quem perdeu o registro; nulo quando o app não avisa.
/// </param>
public sealed record AssignmentHandoff(
    string Target,
    Guid? From,
    Guid? To,
    Guid? ActorId,
    string AssignedKind,
    string? TakenKind);

/// <summary>
/// Os avisos de uma troca de responsável, iguais em todos os apps: quem recebe ganha o aviso (menos
/// quando pegou para si), quem perdeu ganha o dele (menos quando foi ele que repassou) e o aviso ainda
/// não lido de quem perdeu sai. Grava na transação do contexto do app, como o <see cref="INotifier"/>.
/// </summary>
public sealed class AssignmentNotices(INotifier notifier)
{
    public async Task NotifyAsync(AssignmentHandoff handoff, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(handoff);
        if (handoff.From == handoff.To)
        {
            return;
        }

        if (handoff.From is { } from)
        {
            await notifier.WithdrawAsync(handoff.Target, [from], [handoff.AssignedKind], cancellationToken);
            if (handoff.TakenKind is { } taken)
            {
                // O notificador tira quem fez: quem repassou o que era seu não é avisado.
                await notifier.NotifyAsync(new NotificationRequest(taken, handoff.Target, [from], handoff.ActorId), cancellationToken);
            }
        }

        if (handoff.To is { } to)
        {
            // Quem pegou para si é quem fez: também fica de fora.
            await notifier.NotifyAsync(new NotificationRequest(handoff.AssignedKind, handoff.Target, [to], handoff.ActorId), cancellationToken);
        }
    }
}
