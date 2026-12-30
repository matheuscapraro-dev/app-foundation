
namespace Foundation.Identity;

/// <param name="IsYou">É a pessoa logada (a tela não oferece remover a si mesma).</param>
public sealed record MemberResponse(
    Guid UserId,
    string Name,
    string Email,
    Role Role,
    DateTimeOffset JoinedAt,
    bool IsYou);

/// <summary>Uma pessoa da equipe, como os seletores de responsável a mostram.</summary>
public sealed record TeamMemberResponse(Guid Id, string Name);

/// <param name="Expired">Passou do prazo sem ser aceito; reenviar renova.</param>
public sealed record InvitationResponse(
    Guid Id,
    string Email,
    Role Role,
    string InvitedByName,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    bool Expired);

/// <summary>O que a tela do convite mostra antes de aceitar. Quem tem o link é a pessoa convidada.</summary>
/// <param name="AccountExists">Já há conta com o e-mail convidado: a pessoa entra para aceitar.</param>
public sealed record InvitationPreviewResponse(
    string CompanyName,
    string InvitedByName,
    string Email,
    Role Role,
    bool AccountExists);
