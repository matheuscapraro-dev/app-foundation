using Foundation.Domain;


namespace Foundation.Identity;

// Pedidos de e-mail. Só ids: o token do link é gerado por quem envia, nunca viaja no evento.

/// <summary>
/// Conferir se a pessoa ainda usa o app (login, entrada ou saída de empresa), para o registro de
/// acesso no provedor de identidade acompanhar. Só o id: quem confere lê o estado atual.
/// </summary>
[DomainEvent("user.access_review_requested")]
public sealed record AccessReviewRequested(Guid UserId) : IDomainEvent;

[DomainEvent("invitation.sent")]
public sealed record InvitationSent(Guid InvitationId, Guid SendId) : IDomainEvent;

/// <summary>
/// A empresa ganhou a organização do provedor de identidade (no cadastro ou quando o dono entra): a partir daqui os
/// outros apps a reconhecem. Quem guarda a equipe que os outros apps contaram aplica nela o que já sabia.
/// </summary>
[DomainEvent("tenant.organization_linked")]
public sealed record TenantOrganizationLinked(Guid TenantId, string OrganizationId) : IDomainEvent;
