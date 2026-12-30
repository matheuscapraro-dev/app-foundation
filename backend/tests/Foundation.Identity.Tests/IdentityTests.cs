using Microsoft.EntityFrameworkCore;
using Foundation.Application;
using Foundation.Domain;

namespace Foundation.Identity.Tests;

/// <summary>
/// A identidade num app de prova: cadastro, login, convite, papéis, equipe e sessões, pelos casos de
/// uso (o Mediator do app acha os handlers do pacote) e num Postgres de verdade.
/// </summary>
public sealed class IdentityTests(IdentityApp app) : IClassFixture<IdentityApp>
{
    private const string Provider = "foundation";

    private static readonly string[] TeamNames = ["Dona convida", "Dona convidada"];

    [Fact]
    public async Task Signing_up_creates_the_app_company_the_owner_and_a_session()
    {
        var identity = Person("dona");

        await using (var request = app.Begin())
        {
            var login = await request.Send(new CompleteExternalLogin.Command(identity, InvitationToken: null));
            Assert.Equal(ExternalLoginOutcome.SignupRequired, login.Value.Outcome);
        }

        AuthSession signedUp;
        await using (var request = app.Begin())
        {
            var result = await request.Send(new CompleteExternalSignup.Command(identity, "  Oficina Norte "));
            signedUp = result.Value;
        }

        var me = signedUp.User;
        Assert.Equal(Role.Owner, me.Role);
        Assert.Equal("Oficina Norte", me.Tenant.Name);
        Assert.Equal(new[] { RolePermissions.OrdersRead, RolePermissions.UsersManage }, me.Permissions);
        Assert.Equal(42, me.StreamSeq);
        Assert.True(me.EmailVerified);

        var session = await ValidateAsync(signedUp.Session.Token);
        Assert.Equal(Role.Owner, session.Role);
        Assert.Equal(me.Tenant.Id, session.TenantId);

        await using var check = app.Begin();
        var company = await check.Db.Companies.SingleAsync(candidate => candidate.Id == me.Tenant.Id, TestContext.Current.CancellationToken);
        Assert.Equal("Oficina Norte", company.Name);
        var events = await check.Db.SecurityEvents
            .Where(securityEvent => securityEvent.UserId == me.Id)
            .Select(securityEvent => securityEvent.Type)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Contains(SecurityEventTypes.Registered, events);
        Assert.Contains(SecurityEventTypes.LoginSucceeded, events);
    }

    [Fact]
    public async Task Logging_in_again_enters_the_same_account_and_company()
    {
        var identity = Person("retorno");
        var owner = await SignUpAsync(identity, "Retorno");

        await using var request = app.Begin();
        var login = await request.Send(new CompleteExternalLogin.Command(identity, InvitationToken: null));

        Assert.Equal(ExternalLoginOutcome.SignedIn, login.Value.Outcome);
        Assert.Equal(owner.UserId, login.Value.Session!.User.Id);
        Assert.Equal(owner.TenantId, login.Value.Session.User.Tenant.Id);
    }

    [Fact]
    public async Task An_invited_person_enters_with_the_role_of_the_invitation()
    {
        var owner = await SignUpAsync(Person("convida"), "Convites");
        var guest = Person("convidada");

        await using (var request = app.Begin(owner))
        {
            var invited = await request.Send(new InviteMember.Command(guest.Email!, Role.Agent));
            Assert.True(invited.IsSuccess);
        }

        var email = await SendInvitationEmailAsync(owner, guest.Email!);
        Assert.Equal("Convites", email.CompanyName);
        Assert.Equal("Dona convida", email.InviterName);

        await using (var request = app.Begin())
        {
            var preview = await request.Send(new GetInvitation.Query(email.Token));
            Assert.Equal(Role.Agent, preview.Value.Role);
            Assert.False(preview.Value.AccountExists);
        }

        ExternalLoginResult joined;
        await using (var request = app.Begin())
        {
            joined = (await request.Send(new CompleteExternalLogin.Command(guest, email.Token))).Value;
        }

        Assert.Equal(ExternalLoginOutcome.SignedIn, joined.Outcome);
        Assert.Equal(Role.Agent, joined.Session!.User.Role);
        Assert.Equal(new[] { RolePermissions.OrdersRead }, joined.Session.User.Permissions);

        await using var list = app.Begin(owner);
        var members = await list.Send(new ListMembers.Query());
        Assert.Equal(TeamNames, members.Value.Select(member => member.Name).Order(StringComparer.Ordinal));
        Assert.Empty((await list.Send(new ListInvitations.Query())).Value);
    }

    [Fact]
    public async Task An_invitation_link_works_once()
    {
        var owner = await SignUpAsync(Person("uma-vez"), "Uma vez");
        var guest = Person("uma-vez-convidada");
        await using (var request = app.Begin(owner))
        {
            await request.Send(new InviteMember.Command(guest.Email!, Role.Manager));
        }

        var email = await SendInvitationEmailAsync(owner, guest.Email!);
        await using (var request = app.Begin())
        {
            await request.Send(new CompleteExternalLogin.Command(guest, email.Token));
        }

        await using var again = app.Begin();
        var second = await again.Send(new CompleteExternalLogin.Command(Person("outra"), email.Token));
        Assert.Equal(MemberErrors.InvitationInvalid, second.Error);
    }

    [Fact]
    public async Task An_invitation_link_only_works_for_the_invited_email()
    {
        var owner = await SignUpAsync(Person("so-o-e-mail"), "Só o e-mail");
        var guest = Person("so-o-e-mail-convidada");
        await using (var request = app.Begin(owner))
        {
            await request.Send(new InviteMember.Command(guest.Email!, Role.Admin));
        }

        var email = await SendInvitationEmailAsync(owner, guest.Email!);

        var stranger = Person("encaminhado");
        await using (var request = app.Begin())
        {
            var newAccount = await request.Send(new CompleteExternalLogin.Command(stranger, email.Token));
            Assert.Equal(MemberErrors.InvitationEmailMismatch, newAccount.Error);
        }

        var existing = Person("conta-existente");
        await SignUpAsync(existing, "Outra empresa");
        await using (var request = app.Begin())
        {
            var loggedIn = await request.Send(new CompleteExternalLogin.Command(existing, email.Token));
            Assert.Equal(MemberErrors.InvitationEmailMismatch, loggedIn.Error);
        }

        await using var join = app.Begin();
        var joined = await join.Send(new CompleteExternalLogin.Command(guest, email.Token));
        Assert.Equal(Role.Admin, joined.Value.Session!.User.Role);
    }

    [Fact]
    public async Task A_new_person_with_a_waiting_invitation_enters_without_the_link()
    {
        var owner = await SignUpAsync(Person("sem-link"), "Sem link");
        var guest = Person("sem-link-convidada");
        await using (var request = app.Begin(owner))
        {
            await request.Send(new InviteMember.Command(guest.Email!, Role.Manager));
        }

        await SendInvitationEmailAsync(owner, guest.Email!);

        await using (var request = app.Begin())
        {
            var login = (await request.Send(new CompleteExternalLogin.Command(guest, InvitationToken: null))).Value;
            Assert.Equal(ExternalLoginOutcome.SignedIn, login.Outcome);
            Assert.Equal(owner.TenantId, login.Session!.User.Tenant.Id);
            Assert.Equal(Role.Manager, login.Session.User.Role);
        }

        await using var list = app.Begin(owner);
        Assert.Empty((await list.Send(new ListInvitations.Query())).Value);
    }

    [Fact]
    public async Task An_existing_account_with_a_waiting_invitation_joins_without_the_link()
    {
        var owner = await SignUpAsync(Person("sem-link-dona"), "Convida sem link");
        var guest = Person("sem-link-existente");
        await SignUpAsync(guest, "Empresa própria");
        await using (var request = app.Begin(owner))
        {
            await request.Send(new InviteMember.Command(guest.Email!, Role.Agent));
        }

        await SendInvitationEmailAsync(owner, guest.Email!);

        await using var login = app.Begin();
        var result = (await login.Send(new CompleteExternalLogin.Command(guest, InvitationToken: null))).Value;
        Assert.Equal(owner.TenantId, result.Session!.User.Tenant.Id);
        Assert.Equal(Role.Agent, result.Session.User.Role);
    }

    [Fact]
    public async Task A_waiting_invitation_needs_the_email_confirmed_by_the_provider()
    {
        var owner = await SignUpAsync(Person("sem-confirmar"), "Sem confirmar");
        var guest = Person("sem-confirmar-convidada") with { EmailVerified = false };
        await using (var request = app.Begin(owner))
        {
            await request.Send(new InviteMember.Command(guest.Email!, Role.Agent));
        }

        await SendInvitationEmailAsync(owner, guest.Email!);

        await using var login = app.Begin();
        var result = await login.Send(new CompleteExternalLogin.Command(guest, InvitationToken: null));
        Assert.NotEqual(ExternalLoginOutcome.SignedIn, result.IsSuccess ? result.Value.Outcome : default);
    }

    [Fact]
    public async Task An_admin_neither_resends_nor_revokes_an_owner_invitation()
    {
        var owner = await SignUpAsync(Person("hierarquia"), "Hierarquia");
        var admin = await InviteAndJoinAsync(owner, Person("hierarquia-admin"), Role.Admin);
        var future = Person("hierarquia-dona");
        await using (var request = app.Begin(owner))
        {
            await request.Send(new InviteMember.Command(future.Email!, Role.Owner));
        }

        Guid invitationId;
        await using (var request = app.Begin(owner))
        {
            var normalized = EmailAddresses.Normalize(future.Email!);
            invitationId = (await request.Db.Invitations.SingleAsync(candidate => candidate.Email == normalized, TestContext.Current.CancellationToken)).Id;
        }

        await using (var request = app.Begin(admin))
        {
            Assert.Equal(MemberErrors.CannotManageRole, (await request.Send(new ResendInvitation.Command(invitationId))).Error);
            Assert.Equal(MemberErrors.CannotManageRole, (await request.Send(new RevokeInvitation.Command(invitationId))).Error);
        }

        await using (var request = app.Begin(owner))
        {
            Assert.True((await request.Send(new ResendInvitation.Command(invitationId))).IsSuccess);
        }

        await using var check = app.Begin();
        Assert.True(await check.Db.SecurityEvents.AnyAsync(
            securityEvent => securityEvent.UserId == owner.UserId && securityEvent.Type == SecurityEventTypes.InvitationResent,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_company_never_loses_its_last_owner()
    {
        var owner = await SignUpAsync(Person("unica"), "Única");

        await using var request = app.Begin(owner);
        var demoted = await request.Send(new ChangeMemberRole.Command(owner.UserId, Role.Admin));

        Assert.Equal(MemberErrors.LastOwner, demoted.Error);
    }

    [Fact]
    public async Task A_new_role_and_a_removal_apply_to_open_sessions_and_the_app_undoes_its_part()
    {
        var owner = await SignUpAsync(Person("chefe"), "Equipe");
        var member = await InviteAndJoinAsync(owner, Person("equipe"), Role.Agent);

        await using (var request = app.Begin(owner))
        {
            var promoted = await request.Send(new ChangeMemberRole.Command(member.UserId, Role.Admin));
            Assert.Equal(Role.Admin, promoted.Value.Role);
        }

        Assert.Equal(Role.Admin, (await ValidateAsync(member.Token)).Role);

        await using (var request = app.Begin(owner))
        {
            Assert.True((await request.Send(new RemoveMember.Command(member.UserId))).IsSuccess);
        }

        await using var check = app.Begin();
        Assert.Null(await check.Get<SessionManager>().ValidateAsync(member.Token, TestContext.Current.CancellationToken));
        var offboarded = await check.Db.SecurityEvents.SingleAsync(
            securityEvent => securityEvent.UserId == member.UserId && securityEvent.Type == OffboardingHook.Offboarded,
            TestContext.Current.CancellationToken);
        Assert.Equal(owner.UserId.ToString(), offboarded.Detail);
    }

    [Fact]
    public async Task A_service_identity_with_a_membership_is_not_on_the_team()
    {
        // O cérebro tem usuário e vínculo para entrar no /mcp, mas ninguém o escolhe como responsável.
        var owner = await SignUpAsync(Person("servico"), "Serviço");
        await using (var request = app.Begin(owner))
        {
            var email = $"servico-{Guid.CreateVersion7():N}@app.local";
            var service = User.CreateFromExternal(
                new ExternalIdentityInfo(Provider, IdentityApp.ServiceSubject, email, true, "Cérebro"), email, emailVerified: true, DateTimeOffset.UtcNow);
            request.Db.Users.Add(service);
            request.Db.Memberships.Add(Membership.Create(owner.TenantId, service.Id, Role.Agent));
            await request.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var list = app.Begin(owner);
        Assert.Equal(["Dona servico"], (await list.Send(new ListTeam.Query())).Value.Select(member => member.Name));
        Assert.Equal(["Dona servico"], (await list.Send(new ListMembers.Query())).Value.Select(member => member.Name));
    }

    [Fact]
    public async Task Sessions_are_listed_with_the_company_and_can_be_ended()
    {
        var identity = Person("sessoes");
        var first = await SignUpAsync(identity, "Sessões");
        SignedIn second;
        await using (var request = app.Begin())
        {
            var login = await request.Send(new CompleteExternalLogin.Command(identity, InvitationToken: null));
            second = await ValidateAsync(login.Value.Session!.Session.Token);
        }

        await using (var request = app.Begin(second))
        {
            var sessions = (await request.Send(new ListSessions.Query())).Value;
            Assert.Equal(2, sessions.Count);
            Assert.All(sessions, session => Assert.Equal("Sessões", session.TenantName));
            Assert.Single(sessions, session => session.Current);

            Assert.True((await request.Send(new RevokeOtherSessions.Command())).IsSuccess);
        }

        await using var check = app.Begin();
        var manager = check.Get<SessionManager>();
        Assert.Null(await manager.ValidateAsync(first.Token, TestContext.Current.CancellationToken));
        Assert.NotNull(await manager.ValidateAsync(second.Token, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_invalid_invitation_is_refused_by_validation()
    {
        var owner = await SignUpAsync(Person("valida"), "Validação");

        await using var request = app.Begin(owner);
        var invited = await request.Send(new InviteMember.Command("sem-arroba", Role.Agent));

        Assert.Equal(Error.ValidationCode, invited.Error.Code);
    }

    [Fact]
    public async Task Identity_tables_keep_their_names_and_the_app_company_keeps_its_columns()
    {
        await using var request = app.Begin();
        var model = request.Db.Model;

        Assert.Equal("users", model.FindEntityType(typeof(User))!.GetTableName());
        Assert.Equal("external_identities", model.FindEntityType(typeof(ExternalIdentity))!.GetTableName());
        Assert.Equal("memberships", model.FindEntityType(typeof(Membership))!.GetTableName());
        Assert.Equal("invitations", model.FindEntityType(typeof(Invitation))!.GetTableName());
        Assert.Equal("sessions", model.FindEntityType(typeof(Session))!.GetTableName());
        Assert.Equal("security_events", model.FindEntityType(typeof(SecurityEvent))!.GetTableName());
        var company = model.FindEntityType(typeof(Company))!;
        Assert.Equal("tenants", company.GetTableName());
        Assert.NotNull(company.FindProperty(nameof(Company.Segment)));
        Assert.Null(model.FindEntityType(typeof(TenantBase)));
    }

    [Theory]
    [InlineData(false, true, "dona@exemplo.test", true)]
    [InlineData(false, false, "dona@exemplo.test", false)]
    [InlineData(false, true, "outra@exemplo.test", false)]
    [InlineData(true, false, "outra@exemplo.test", true)]
    public void Only_open_signup_or_a_proven_bootstrap_owner_creates_a_company(bool open, bool verified, string email, bool allowed)
    {
        var options = new AuthOptions { AllowSelfSignup = open, BootstrapOwners = [" Dona@Exemplo.test "] };

        Assert.Equal(allowed, options.MayCreateCompany(new ExternalIdentityInfo(Provider, "sub", email, verified, "Dona")));
    }

    [Fact]
    public void Signup_requires_the_company_name()
    {
        var validator = new CompleteExternalSignup.Validator();
        var identity = new ExternalIdentityInfo(Provider, "sub", "ana@exemplo.test", EmailVerified: true, "Ana");

        Assert.False(validator.Validate(new CompleteExternalSignup.Command(identity, " ")).IsValid);
        Assert.False(validator.Validate(new CompleteExternalSignup.Command(identity, new string('a', TenantBase.MaxNameLength + 1))).IsValid);
        Assert.True(validator.Validate(new CompleteExternalSignup.Command(identity, "Oficina")).IsValid);
    }

    [Fact]
    public void Commands_with_secrets_do_not_leak_them_through_ToString()
    {
        Assert.DoesNotContain("segredo", new AcceptInvitation.Command("segredo").ToString(), StringComparison.Ordinal);
    }

    private static ExternalIdentityInfo Person(string name) =>
        new(Provider, $"sub-{name}-{Guid.CreateVersion7():N}", $"{name}-{Guid.CreateVersion7():N}@exemplo.test", EmailVerified: true, $"Dona {name}");

    private async Task<SignedIn> SignUpAsync(ExternalIdentityInfo identity, string company)
    {
        await using var request = app.Begin();
        var result = await request.Send(new CompleteExternalSignup.Command(identity, company));
        Assert.True(result.IsSuccess, result.IsFailure ? $"{result.Error.Code}: {result.Error.Message}" : null);
        return await ValidateAsync(result.Value.Session.Token);
    }

    private async Task<SignedIn> InviteAndJoinAsync(SignedIn owner, ExternalIdentityInfo guest, Role role)
    {
        await using (var request = app.Begin(owner))
        {
            await request.Send(new InviteMember.Command(guest.Email!, role));
        }

        var email = await SendInvitationEmailAsync(owner, guest.Email!);
        await using var join = app.Begin();
        var joined = await join.Send(new CompleteExternalLogin.Command(guest, email.Token));
        return await ValidateAsync(joined.Value.Session!.Session.Token);
    }

    /// <summary>Faz o que o worker faz com o evento do convite: gera o link e manda o e-mail.</summary>
    private async Task<InvitationEmail> SendInvitationEmailAsync(SignedIn owner, string email)
    {
        await using var request = app.Begin(owner);
        var normalized = EmailAddresses.Normalize(email);
        var invitation = await request.Db.Invitations.SingleAsync(candidate => candidate.Email == normalized, TestContext.Current.CancellationToken);
        await request.Get<IDomainEventHandler<InvitationSent>>()
            .Handle(new InvitationSent(invitation.Id, invitation.SendId), TestContext.Current.CancellationToken);
        return app.Mailer.Sent.Last(sent => sent.To == normalized);
    }

    private async Task<SignedIn> ValidateAsync(string token)
    {
        await using var request = app.Begin();
        var session = await request.Get<SessionManager>().ValidateAsync(token, TestContext.Current.CancellationToken);
        Assert.NotNull(session);
        return new SignedIn(session.UserId, session.TenantId, session.SessionId, session.Role, token);
    }
}
