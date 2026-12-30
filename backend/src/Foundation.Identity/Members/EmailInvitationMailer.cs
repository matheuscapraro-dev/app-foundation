using Microsoft.Extensions.Options;
using Foundation.Application;
using Foundation.Application.Email;

namespace Foundation.Identity;

/// <summary>
/// O convite padrão: em português, com o nome do produto e o link para a tela de convite do front
/// (<c>/invite?token=...</c>), pelo <see cref="IEmailSender"/> do app. O app troca registrando o seu
/// <see cref="IInvitationMailer"/>.
/// </summary>
internal sealed class EmailInvitationMailer(IEmailSender sender, IOptions<AppOptions> options) : IInvitationMailer
{
    /// <summary>A tela do front que abre o convite (a mesma das telas da plataforma).</summary>
    public const string InvitePath = "/invite";

    public Task SendAsync(InvitationEmail invitation, CancellationToken cancellationToken)
    {
        var app = options.Value;
        var message = EmailLayout.ActionEmail(
            invitation.To,
            toName: null,
            $"{invitation.InviterName} convidou você para a {invitation.CompanyName} no {app.ProductName}",
            [$"{invitation.InviterName} convidou você para entrar na equipe da {invitation.CompanyName} no {app.ProductName}."],
            ("Aceitar convite", app.LinkTo(InvitePath, invitation.Token)),
            "O convite vale por 7 dias. Se você não esperava este convite, ignore este e-mail.");

        return sender.SendAsync(message, cancellationToken);
    }
}
