using FluentValidation;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>
/// O provedor de identidade avisou (logout back-channel) que uma sessão dele terminou: a pessoa
/// saiu em outro app do ecossistema, ou foi desligada na central. Encerra as sessões do app que
/// nasceram daquela sessão; sem <c>sid</c>, todas as da pessoa que entraram por esse provedor.
/// O token do aviso já foi validado (assinatura, emissor, audiência) pela API.
/// <para>
/// Só encerra sessões criadas até a emissão do aviso. A mesma sessão do provedor pode originar um
/// login novo logo depois (a pessoa entrou de novo), e um aviso atrasado ou repetido não pode
/// derrubar esse login novo: sem isso, apps abertos em duas abas entram num ciclo de sair e entrar.
/// </para>
/// </summary>
public static class EndExternalSession
{
    /// <param name="ExternalSessionId">O <c>sid</c> do aviso; nulo encerra todas as sessões da pessoa.</param>
    /// <param name="Subject">O <c>sub</c> do aviso: a pessoa no provedor.</param>
    /// <param name="IssuedAt">Quando o provedor emitiu o aviso (<c>iat</c>).</param>
    public sealed record Command(string Provider, string? ExternalSessionId, string? Subject, DateTimeOffset IssuedAt)
        : ICommand<Result<int>>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(command => command.Provider).NotEmpty().MaximumLength(ExternalIdentity.MaxProviderLength);
            RuleFor(command => command)
                .Must(command => !string.IsNullOrEmpty(command.ExternalSessionId) || !string.IsNullOrEmpty(command.Subject))
                .WithMessage("O aviso precisa dizer a sessão ou a pessoa.");
        }
    }

    public sealed class Handler(IIdentityDbContext db, SessionManager sessions, SecurityLog securityLog)
        : ICommandHandler<Command, Result<int>>
    {
        public async ValueTask<Result<int>> Handle(Command command, CancellationToken cancellationToken)
        {
            Guid? userId = null;
            if (command.Subject is { Length: > 0 } subject)
            {
                userId = await db.Users
                    .Where(user => user.ExternalIdentities.Any(identity =>
                        identity.Provider == command.Provider && identity.Subject == subject))
                    .Select(user => (Guid?)user.Id)
                    .FirstOrDefaultAsync(cancellationToken);
            }

            var ended = await sessions.RevokeExternalAsync(
                command.Provider,
                command.ExternalSessionId,
                userId,
                command.IssuedAt,
                cancellationToken);
            if (ended > 0)
            {
                securityLog.Record(SecurityEventTypes.SessionEndedByProvider, userId, tenantId: null, command.Provider);
                await db.SaveChangesAsync(cancellationToken);
            }

            return ended;
        }
    }
}
