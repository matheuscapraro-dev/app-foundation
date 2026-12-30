using Mediator;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Foundation.Domain;
using Foundation.Web;

namespace Foundation.Identity.AspNetCore;

public sealed record AuthOptionsResponse(string Provider, string Name, string? AccountUrl, string? HomeUrl);

public sealed record PendingSignupResponse(string Provider, string? Email, string? Name);

public sealed record CompleteSignupRequest(string CompanyName);

public sealed record LogoutResponse(string? RedirectUrl);

public sealed record SwitchTenantRequest(Guid TenantId);

public sealed record InvitationTokenRequest(string Token);

/// <summary>O que o app decide nas rotas da identidade.</summary>
public sealed class IdentityEndpointOptions
{
    /// <summary>
    /// Permissão para ver quem é da equipe (só id e nome, para escolher um responsável). Nula: basta
    /// estar logado.
    /// </summary>
    public string? TeamPermission { get; set; }
}

public static class IdentityEndpoints
{
    /// <summary>
    /// As rotas de conta e de equipe, no grupo da API do app (o mesmo prefixo de
    /// <see cref="IdentityWebOptions.ApiPrefix"/>): <c>/auth</c> (login pelo provedor de identidade, cadastro,
    /// "quem sou eu", troca de empresa, sessões, saída e os avisos do provedor), <c>/members</c>,
    /// <c>/invitations</c> e <c>/team</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapFoundationIdentityEndpoints(
        this IEndpointRouteBuilder routes,
        Action<IdentityEndpointOptions>? configure = null) =>
        routes.MapFoundationAuthEndpoints().MapFoundationMemberEndpoints(configure);

    /// <summary>Só as rotas de conta (<c>/auth</c>), para o app escolher onde elas entram no contrato.</summary>
    public static IEndpointRouteBuilder MapFoundationAuthEndpoints(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var auth = routes.MapGroup("/auth").WithTags("Auth").TenantAgnostic();
        MapSession(auth);
        MapExternal(auth);
        MapSessions(auth);
        return routes;
    }

    /// <summary>Só as rotas de equipe (<c>/members</c>, <c>/invitations</c>, <c>/team</c>).</summary>
    public static IEndpointRouteBuilder MapFoundationMemberEndpoints(
        this IEndpointRouteBuilder routes,
        Action<IdentityEndpointOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var options = new IdentityEndpointOptions();
        configure?.Invoke(options);

        MapMembers(routes.MapGroup("/members").WithTags("Members"));
        MapInvitations(routes.MapGroup("/invitations").WithTags("Members"));

        // Para escolher um responsável: quem vê o trabalho da equipe precisa saber quem é da equipe.
        var team = routes.MapGet("/team", async (ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new ListTeam.Query(), cancellationToken)).ToOk())
            .WithTags("Members")
            .WithName("ListTeam")
            .WithSummary("Quem é da equipe, só com id e nome.")
            .Produces<IReadOnlyList<TeamMemberResponse>>();
        if (options.TeamPermission is { } permission)
        {
            team.RequirePermission(permission);
        }

        return routes;
    }

    private static void MapSession(RouteGroupBuilder group)
    {
        // Anônimo de propósito: mesmo com a sessão já expirada, sair precisa limpar o cookie.
        group.MapPost("/logout", async (
                ISender sender,
                HttpContext http,
                IOptions<AuthOptions> options,
                ExternalLogout externalLogout,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(new Logout.Command(), cancellationToken);
                SessionCookie.Delete(http.Response, options.Value.Session);
                if (result.IsFailure)
                {
                    return ApiResults.Problem(result.Error);
                }

                // Sair do app também sai do provedor de identidade (que avisa os outros apps).
                var auth = options.Value;
                var redirectUrl = result.Value.AuthMethod == auth.CentralProvider
                    ? await externalLogout.EndSessionUrlAsync(auth.CentralProvider, result.Value.IdTokenHint, cancellationToken)
                    : null;
                return TypedResults.Ok(new LogoutResponse(redirectUrl));
            })
            .WithName("Logout")
            .WithSummary("Revoga a sessão atual e apaga o cookie. Devolve o endereço que encerra a sessão no provedor de identidade.")
            .AllowAnonymous()
            .Produces<LogoutResponse>();

        group.MapGet("/me", async (ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new GetCurrentUser.Query(), cancellationToken)).ToOk())
            .WithName("GetCurrentUser")
            .WithSummary("Usuário autenticado, empresa ativa, empresas dele e permissões.")
            .Produces<CurrentUserResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/apps", async (ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new ListEcosystemApps.Query(), cancellationToken)).ToOk())
            .WithName("ListEcosystemApps")
            .WithSummary("Os apps do ecossistema que a pessoa pode abrir, com este marcado, para o menu de troca de app.")
            .Produces<EcosystemAppsResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/switch-tenant", async (
                SwitchTenantRequest request,
                ISender sender,
                HttpResponse response,
                IOptions<AuthOptions> options,
                CancellationToken cancellationToken) =>
            SignIn(await sender.Send(new SwitchTenant.Command(request.TenantId), cancellationToken), response, options.Value))
            .WithName("SwitchTenant")
            .WithSummary("Passa a trabalhar em outra empresa da pessoa. Troca o cookie de sessão.")
            .Produces<CurrentUserResponse>()
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    private static void MapExternal(RouteGroupBuilder group)
    {
        group.MapGet("/options", (ExternalProviderRegistry registry) =>
                TypedResults.Ok(new AuthOptionsResponse(
                    registry.Provider.Key,
                    registry.Provider.DisplayName,
                    registry.Provider.AccountUrl,
                    registry.Provider.HomeUrl)))
            .WithName("GetAuthOptions")
            .WithSummary("Como se entra neste app: o provedor de identidade e a central da conta dele.")
            .AllowAnonymous()
            .Produces<AuthOptionsResponse>();

        // Navegação do navegador (link), não chamada de fetch: responde com redirecionamento.
        group.MapGet("/external/{provider}/start", (
                string provider,
                string? returnTo,
                string? invite,
                string? intent,
                string? loginHint,
                ExternalProviderRegistry registry,
                FrontLinks links) =>
            {
                if (registry.Find(provider) is null)
                {
                    return Results.Redirect(links.Failure(AuthErrors.ProviderUnavailable.Code, invite));
                }

                var properties = new AuthenticationProperties();
                properties.Items[ExternalLoginItems.ReturnTo] = returnTo;
                properties.Items[ExternalLoginItems.Invitation] = invite;
                if (loginHint is { Length: > 0 and <= 320 })
                {
                    properties.Items[ExternalLoginItems.LoginHint] = loginHint;
                }

                // OIDC "prompt": "create" abre direto o cadastro; "select_account" pergunta com qual
                // conta entrar, em vez de seguir sozinho com a sessão que já estiver aberta lá.
                var prompt = intent switch
                {
                    "signup" => "create",
                    "switch" => "select_account",
                    _ => null,
                };
                if (prompt is not null)
                {
                    properties.Items[ExternalLoginItems.Prompt] = prompt;
                }

                return Results.Challenge(properties, [provider]);
            })
            .WithName("StartExternalLogin")
            .WithSummary("Começa o login pelo provedor de identidade (intent=signup: o cadastro; intent=switch: escolher a conta). Abrir como link, não por fetch.")
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .ExcludeFromDescription();

        // Chamado pelo provedor, servidor para servidor (sem cookie nem Origin): não passa pela
        // proteção contra CSRF, e quem autentica é a assinatura do logout token.
        group.MapPost("/external/{provider}/backchannel-logout", (string provider, HttpContext http, ExternalLogout logout) =>
                logout.ReceiveAsync(provider, http))
            .WithName("ReceiveBackchannelLogout")
            .AllowAnonymous()
            .DisableAntiforgery()
            .ExcludeFromDescription();

        // Também servidor para servidor (Zitadel Actions): quem autentica é a assinatura do aviso.
        group.MapPost("/external/{provider}/account-events", (string provider, HttpContext http, AccountEvents events) =>
                events.ReceiveAsync(provider, http))
            .WithName("ReceiveAccountEvent")
            .AllowAnonymous()
            .DisableAntiforgery()
            .ExcludeFromDescription();

        group.MapGet("/signup/external", (HttpRequest request, ExternalSignupTicket ticket) =>
                ticket.Read(request) is { Identity: var identity }
                    ? Results.Ok(new PendingSignupResponse(identity.Provider, identity.Email, identity.Name))
                    : ApiResults.Problem(AuthErrors.SignupExpired))
            .WithName("GetPendingSignup")
            .WithSummary("Cadastro pelo provedor de identidade em andamento: quem é a pessoa, para a tela confirmar.")
            .AllowAnonymous()
            .Produces<PendingSignupResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/signup/external", async (
                CompleteSignupRequest request,
                HttpRequest httpRequest,
                HttpResponse response,
                ExternalSignupTicket ticket,
                ISender sender,
                IOptions<AuthOptions> options,
                CancellationToken cancellationToken) =>
            {
                if (ticket.Read(httpRequest) is not { } pending)
                {
                    return ApiResults.Problem(AuthErrors.SignupExpired);
                }

                var result = await sender.Send(
                    new CompleteExternalSignup.Command(pending.Identity, request.CompanyName, pending.ExternalSession),
                    cancellationToken);
                if (result.IsSuccess)
                {
                    ticket.Delete(response);
                }

                return SignIn(result, response, options.Value);
            })
            .WithName("CompleteExternalSignup")
            .WithSummary("Conclui o cadastro pelo provedor de identidade: cria a empresa e entra.")
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .Produces<CurrentUserResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static void MapSessions(RouteGroupBuilder group)
    {
        group.MapGet("/sessions", async (ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new ListSessions.Query(), cancellationToken)).ToOk())
            .WithName("ListSessions")
            .WithSummary("Sessões abertas da pessoa, em todas as empresas dela.")
            .Produces<IReadOnlyList<SessionResponse>>();

        group.MapDelete("/sessions/{id:guid}", async (Guid id, ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new RevokeSession.Command(id), cancellationToken)).ToNoContent())
            .WithName("RevokeSession")
            .WithSummary("Encerra uma sessão da própria pessoa.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/sessions/revoke-others", async (ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new RevokeOtherSessions.Command(), cancellationToken)).ToNoContent())
            .WithName("RevokeOtherSessions")
            .WithSummary("Encerra todas as sessões da pessoa, menos a deste navegador.")
            .Produces(StatusCodes.Status204NoContent);
    }

    private static void MapMembers(RouteGroupBuilder group)
    {
        group.MapGet("/", async (ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new ListMembers.Query(), cancellationToken)).ToOk())
            .WithName("ListMembers")
            .WithSummary("A equipe da empresa, com o papel de cada um.")
            .RequirePermission(IdentityPermissions.ManageMembers)
            .Produces<IReadOnlyList<MemberResponse>>();

        group.MapPatch("/{userId:guid}", async (
                Guid userId,
                ChangeMemberRole.Input input,
                ISender sender,
                CancellationToken cancellationToken) =>
                (await sender.Send(new ChangeMemberRole.Command(userId, input.Role), cancellationToken)).ToOk())
            .WithName("ChangeMemberRole")
            .WithSummary("Muda o papel de alguém. Só o dono mexe em donos; a empresa nunca fica sem dono.")
            .RequirePermission(IdentityPermissions.ManageMembers)
            .Produces<MemberResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/{userId:guid}", async (Guid userId, ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new RemoveMember.Command(userId), cancellationToken)).ToNoContent())
            .WithName("RemoveMember")
            .WithSummary("Tira alguém da empresa e encerra as sessões dela aqui.")
            .RequirePermission(IdentityPermissions.ManageMembers)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static void MapInvitations(RouteGroupBuilder group)
    {
        group.MapGet("/", async (ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new ListInvitations.Query(), cancellationToken)).ToOk())
            .WithName("ListInvitations")
            .WithSummary("Convites ainda não aceitos nem cancelados.")
            .RequirePermission(IdentityPermissions.ManageMembers)
            .Produces<IReadOnlyList<InvitationResponse>>();

        group.MapPost("/", async (InviteMember.Command command, ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(command, cancellationToken)).ToOk())
            .WithName("InviteMember")
            .WithSummary("Convida alguém por e-mail, com um papel. Exige e-mail confirmado de quem convida.")
            .RequirePermission(IdentityPermissions.ManageMembers)
            .Produces<InvitationResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/resend", async (Guid id, ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new ResendInvitation.Command(id), cancellationToken)).ToNoContent())
            .WithName("ResendInvitation")
            .WithSummary("Manda o convite de novo, com link novo e prazo renovado.")
            .RequirePermission(IdentityPermissions.ManageMembers)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/{id:guid}", async (Guid id, ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new RevokeInvitation.Command(id), cancellationToken)).ToNoContent())
            .WithName("RevokeInvitation")
            .WithSummary("Cancela um convite; o link deixa de valer.")
            .RequirePermission(IdentityPermissions.ManageMembers)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // O token vai no corpo (POST), não no endereço, para não ficar em log de acesso.
        group.MapPost("/preview", async (InvitationTokenRequest request, ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new GetInvitation.Query(request.Token), cancellationToken)).ToOk())
            .WithName("PreviewInvitation")
            .WithSummary("O que mostrar a quem abriu o link do convite: empresa, quem convidou, e-mail.")
            .AllowAnonymous()
            .TenantAgnostic()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .Produces<InvitationPreviewResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/accept", async (
                AcceptInvitation.Command command,
                ISender sender,
                HttpResponse response,
                IOptions<AuthOptions> options,
                CancellationToken cancellationToken) =>
            SignIn(await sender.Send(command, cancellationToken), response, options.Value))
            .WithName("AcceptInvitation")
            .WithSummary("Aceita o convite: logado, com a conta atual; sem conta, criando uma com nome e senha.")
            .AllowAnonymous()
            .TenantAgnostic()
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .Produces<CurrentUserResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static IResult SignIn(Result<AuthSession> result, HttpResponse response, AuthOptions options)
    {
        if (result.IsFailure)
        {
            return ApiResults.Problem(result.Error);
        }

        SessionCookie.Append(response, options.Session, result.Value.Session);
        return TypedResults.Ok(result.Value.User);
    }
}
