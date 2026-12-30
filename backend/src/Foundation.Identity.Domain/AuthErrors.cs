using Foundation.Domain;


namespace Foundation.Identity;

public static class AuthErrors
{
    public static readonly Error AccountDisabled =
        Error.Forbidden("auth.account_disabled", "Esta conta está desativada. Fale com quem administra a sua empresa.");

    public static readonly Error EmailInUse =
        Error.Conflict("auth.email_in_use", "Já existe uma conta com este e-mail.");

    public static readonly Error SignupDisabled =
        Error.Forbidden(
            "auth.signup_disabled",
            "Não encontramos uma conta para este acesso, e o cadastro de novas empresas está fechado. " +
            "Peça um convite a quem administra a sua empresa.");

    public static readonly Error CompanyAlreadyUsesApp =
        Error.Conflict(
            "auth.company_already_uses_app",
            "A sua empresa já usa este app. Peça um convite a quem administra a empresa aqui.");

    public static readonly Error NotAuthenticated =
        Error.Unauthorized("auth.not_authenticated", "Faça login para continuar.");

    public static readonly Error NoMembership =
        Error.Forbidden(
            "auth.no_membership",
            "Sua conta não está ligada a nenhuma empresa. Peça um convite a quem administra a sua empresa.");

    public static readonly Error TenantUnavailable =
        Error.Forbidden("auth.tenant_unavailable", "Você não tem acesso a esta empresa.");

    public static readonly Error TenantRequired =
        Error.Forbidden(
            "auth.tenant_required",
            "Sua conta está em mais de uma empresa: diga qual no cabeçalho Foundation-Tenant.");

    public static readonly Error EmailNotVerified =
        Error.Forbidden("auth.email_not_verified", "Confirme seu e-mail no provedor de identidade (Minha conta) antes de fazer isso.");

    public static readonly Error ProviderUnavailable =
        Error.NotFound("auth.provider_unavailable", "Este tipo de login não está disponível.");

    public static readonly Error ProviderAlreadyLinked =
        Error.Conflict(
            "auth.provider_already_linked",
            "Seu e-mail já está ligado a outra conta do provedor de identidade. Fale com quem administra a sua empresa.");

    /// <summary>
    /// O provedor não garante o e-mail, então não vinculamos sozinhos a uma conta que já existe: a
    /// pessoa confirma o e-mail no provedor de identidade e entra de novo.
    /// </summary>
    public static readonly Error LinkRequired =
        Error.Conflict(
            "auth.link_required",
            "Já existe uma conta com este e-mail. Confirme o e-mail no provedor de identidade (Minha conta) e entre de novo.");

    public static readonly Error ExternalEmailMissing =
        Error.Forbidden(
            "auth.external_email_missing",
            "O provedor de identidade não informou seu e-mail. Peça um convite a quem administra a sua empresa.");

    public static readonly Error SessionNotFound =
        Error.NotFound("auth.session_not_found", "Esta sessão já foi encerrada.");

    public static readonly Error SignupExpired =
        Error.NotFound("auth.signup_expired", "O tempo para concluir o cadastro acabou. Comece de novo.");
}

public static class MemberErrors
{
    public static readonly Error NotFound =
        Error.NotFound("member.not_found", "Esta pessoa não faz mais parte da empresa.");

    public static readonly Error CannotManageRole =
        Error.Forbidden("member.cannot_manage_role", "Só o dono pode mexer em donos ou dar o papel de dono.");

    public static readonly Error LastOwner =
        Error.Conflict("member.last_owner", "A empresa precisa de pelo menos um dono.");

    public static readonly Error CannotRemoveSelf =
        Error.Conflict("member.cannot_remove_self", "Você não pode remover a si mesmo da empresa.");

    public static readonly Error AlreadyMember =
        Error.Conflict("invitation.already_member", "Esta pessoa já faz parte da empresa.");

    public static readonly Error AlreadyInvited =
        Error.Conflict("invitation.already_pending", "Já existe um convite pendente para este e-mail. Reenvie o convite, se precisar.");

    public static readonly Error InvitationNotFound =
        Error.NotFound("invitation.not_found", "Este convite não existe mais.");

    public static readonly Error InvitationNotPending =
        Error.Conflict("invitation.not_pending", "Este convite já foi aceito ou cancelado.");

    public static readonly Error InvitationInvalid =
        Error.NotFound("invitation.invalid", "Este convite é inválido, já foi usado ou expirou. Peça um novo a quem convidou você.");

    /// <summary>
    /// O convite é da pessoa do e-mail convidado: quem recebe o link por outro caminho (encaminhado,
    /// vazado) não entra com uma conta de outro e-mail.
    /// </summary>
    public static readonly Error InvitationEmailMismatch =
        Error.Forbidden("invitation.email_mismatch", "Este convite foi enviado para outro e-mail. Entre com a conta desse e-mail para aceitar.");

    /// <summary>Já existe conta com o e-mail convidado: a pessoa entra e aceita logada.</summary>
    public static readonly Error InvitationLoginRequired =
        Error.Conflict("invitation.login_required", "Você já tem uma conta. Entre para aceitar o convite.");
}
