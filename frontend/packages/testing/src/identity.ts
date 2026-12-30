import { http, HttpResponse } from "msw";
import type {
  AuthOptions,
  CurrentUser,
  EcosystemApp,
  Invitation,
  InvitationPreview,
  Member,
  PendingSignup,
  Role,
  SessionInfo,
} from "@foundation/app-shell/identity/types";
import { noContent, problem, unauthenticated } from "@foundation/testing/api";

/**
 * O estado da identidade na API de mentira. O app pode passar o objeto de estado dele (com estes
 * campos), para as provas seguirem mudando `backend.me = null` como sempre.
 */
export interface IdentityState {
  /** Quem está logado; `null` = sem sessão. */
  me: CurrentUser | null;
  sessions: SessionInfo[];
  members: Member[];
  invitations: Invitation[];
  /** Convites que um link (token) abre. */
  invitationLinks: Record<string, InvitationPreview>;
  /** Cadastro pelo provedor de identidade em andamento; `null` = nenhum (o cookie venceu). */
  pendingSignup: PendingSignup | null;
}

export type IdentityOptions = {
  /** As permissões de cada papel no app (vão no "quem sou eu" ao trocar de empresa ou aceitar convite). */
  rolePermissions: Record<Role, string[]>;
  /** Como se entra (GET /auth/options). */
  authOptions?: AuthOptions;
  /** Os apps do ecossistema que a pessoa pode abrir (GET /auth/apps). Sem isso, nenhum. */
  ecosystemApps?: EcosystemApp[];
  /** Para onde a saída manda o navegador (o fim da sessão no provedor de identidade). */
  endSessionUrl?: string;
  /** A empresa que um convite aceito abre (id fixo, para a prova conferir). */
  invitedTenantId?: string;
};

export const TEST_AUTH_OPTIONS: AuthOptions = {
  provider: "foundation",
  name: "provedor de identidade",
  accountUrl: "https://id.foundation.test/conta",
  homeUrl: "https://id.foundation.test/",
};

export const TEST_END_SESSION = "https://id.foundation.test/oidc/v1/end_session?client_id=app-de-prova";

const invitationInvalid = () =>
  problem(
    404,
    "invitation.invalid",
    "Este convite é inválido, já foi usado ou expirou. Peça um novo a quem convidou você.",
  );

const signupExpired = () =>
  problem(404, "auth.signup_expired", "O tempo para concluir o cadastro acabou. Comece de novo.");

/**
 * As rotas de identidade da plataforma na API de mentira (MSW), com os mesmos códigos de erro da de
 * verdade: quem sou eu, como se entra, saída, cadastro, troca de empresa, sessões, equipe e convites.
 */
export function identityHandlers(state: IdentityState, options: IdentityOptions) {
  const authOptions = options.authOptions ?? TEST_AUTH_OPTIONS;
  const endSessionUrl = options.endSessionUrl ?? TEST_END_SESSION;
  const invitedTenantId = options.invitedTenantId ?? "0199a000-0000-7000-8000-0000000000bb";

  return [
    http.get("*/api/v1/auth/me", () => (state.me ? HttpResponse.json(state.me) : unauthenticated())),

    http.get("*/api/v1/auth/options", () => HttpResponse.json(authOptions)),

    http.get("*/api/v1/auth/apps", () =>
      state.me ? HttpResponse.json({ apps: options.ecosystemApps ?? [] }) : unauthenticated(),
    ),

    http.post("*/api/v1/auth/logout", () => {
      state.me = null;
      return HttpResponse.json({ redirectUrl: endSessionUrl });
    }),

    http.get("*/api/v1/auth/signup/external", () =>
      state.pendingSignup ? HttpResponse.json(state.pendingSignup) : signupExpired(),
    ),

    http.post("*/api/v1/auth/signup/external", async ({ request }) => {
      const { companyName } = (await request.json()) as { companyName: string };
      const pending = state.pendingSignup;
      if (!pending) return signupExpired();
      const tenant = { id: crypto.randomUUID(), name: companyName };
      state.me = {
        id: crypto.randomUUID(),
        name: pending.name ?? pending.email ?? "Pessoa",
        email: pending.email ?? "",
        emailVerified: true,
        role: "Owner",
        tenant,
        memberships: [{ tenantId: tenant.id, tenantName: tenant.name, role: "Owner" }],
        permissions: options.rolePermissions.Owner,
        streamSeq: 0,
      };
      state.pendingSignup = null;
      return HttpResponse.json(state.me);
    }),

    http.post("*/api/v1/auth/switch-tenant", async ({ request }) => {
      const me = state.me;
      if (!me) return unauthenticated();
      const { tenantId } = (await request.json()) as { tenantId: string };
      const membership = me.memberships.find((candidate) => candidate.tenantId === tenantId);
      if (!membership) return problem(403, "auth.tenant_unavailable", "Você não tem acesso a esta empresa.");
      state.me = {
        ...me,
        role: membership.role,
        tenant: { id: membership.tenantId, name: membership.tenantName },
        permissions: options.rolePermissions[membership.role],
      };
      return HttpResponse.json(state.me);
    }),

    http.get("*/api/v1/auth/sessions", () =>
      state.me ? HttpResponse.json(state.sessions) : unauthenticated(),
    ),

    http.delete("*/api/v1/auth/sessions/:id", ({ params }) => {
      state.sessions = state.sessions.filter((session) => session.id !== params.id);
      return noContent();
    }),

    http.post("*/api/v1/auth/sessions/revoke-others", () => {
      state.sessions = state.sessions.filter((session) => session.current);
      return noContent();
    }),

    http.get("*/api/v1/members", () => (state.me ? HttpResponse.json(state.members) : unauthenticated())),

    http.get("*/api/v1/team", () =>
      state.me
        ? HttpResponse.json(state.members.map((member) => ({ id: member.userId, name: member.name })))
        : unauthenticated(),
    ),

    http.patch("*/api/v1/members/:userId", async ({ params, request }) => {
      const { role } = (await request.json()) as { role: Role };
      const member = state.members.find((candidate) => candidate.userId === params.userId);
      if (!member) return problem(404, "member.not_found", "Esta pessoa não faz mais parte da empresa.");
      member.role = role;
      return HttpResponse.json(member);
    }),

    http.delete("*/api/v1/members/:userId", ({ params }) => {
      state.members = state.members.filter((member) => member.userId !== params.userId);
      return noContent();
    }),

    http.get("*/api/v1/invitations", () =>
      state.me ? HttpResponse.json(state.invitations) : unauthenticated(),
    ),

    http.post("*/api/v1/invitations", async ({ request }) => {
      const { email, role } = (await request.json()) as { email: string; role: Role };
      if (state.invitations.some((invitation) => invitation.email === email.toLowerCase())) {
        return problem(
          409,
          "invitation.already_pending",
          "Já existe um convite pendente para este e-mail. Reenvie o convite, se precisar.",
        );
      }
      const invitation: Invitation = {
        id: crypto.randomUUID(),
        email: email.toLowerCase(),
        role,
        invitedByName: state.me?.name ?? "",
        createdAt: new Date().toISOString(),
        expiresAt: new Date(Date.now() + 7 * 86_400_000).toISOString(),
        expired: false,
      };
      state.invitations.push(invitation);
      return HttpResponse.json(invitation);
    }),

    http.post("*/api/v1/invitations/:id/resend", () => noContent()),

    http.delete("*/api/v1/invitations/:id", ({ params }) => {
      state.invitations = state.invitations.filter((invitation) => invitation.id !== params.id);
      return noContent();
    }),

    http.post("*/api/v1/invitations/preview", async ({ request }) => {
      const { token } = (await request.json()) as { token: string };
      const preview = state.invitationLinks[token];
      return preview ? HttpResponse.json(preview) : invitationInvalid();
    }),

    http.post("*/api/v1/invitations/accept", async ({ request }) => {
      const { token } = (await request.json()) as { token: string };
      const preview = state.invitationLinks[token];
      if (!preview) return invitationInvalid();
      const base = state.me;
      if (!base) return problem(409, "invitation.login_required", "Entre para aceitar o convite.");

      const tenant = { id: invitedTenantId, name: preview.companyName };
      state.me = {
        ...base,
        role: preview.role,
        tenant,
        permissions: options.rolePermissions[preview.role],
        memberships: [
          ...base.memberships,
          { tenantId: tenant.id, tenantName: tenant.name, role: preview.role },
        ],
      };
      delete state.invitationLinks[token];
      return HttpResponse.json(state.me);
    }),
  ];
}
