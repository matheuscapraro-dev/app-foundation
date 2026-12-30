import { apiRequest, apiUrl } from "@foundation/app-shell/http/client";
import type {
  AuthOptions,
  CurrentUser,
  EcosystemApps,
  Invitation,
  InvitationPreview,
  LogoutResult,
  Member,
  PendingSignup,
  Role,
  SessionInfo,
  TeamMember,
} from "@foundation/app-shell/identity/types";

/** Onde as rotas de identidade da plataforma ficam, debaixo do prefixo da API do app. */
const API = "/api/v1";

type Signal = { signal?: AbortSignal };

/** As chamadas às rotas de identidade da plataforma (as mesmas em todo app). */
export const identityApi = {
  me: ({ signal }: Signal = {}) => apiRequest<CurrentUser>("GET", `${API}/auth/me`, { signal }),
  authOptions: ({ signal }: Signal = {}) => apiRequest<AuthOptions>("GET", `${API}/auth/options`, { signal }),
  apps: ({ signal }: Signal = {}) => apiRequest<EcosystemApps>("GET", `${API}/auth/apps`, { signal }),
  logout: () => apiRequest<LogoutResult>("POST", `${API}/auth/logout`),
  switchTenant: (tenantId: string) =>
    apiRequest<CurrentUser>("POST", `${API}/auth/switch-tenant`, { body: { tenantId } }),
  pendingSignup: ({ signal }: Signal = {}) =>
    apiRequest<PendingSignup>("GET", `${API}/auth/signup/external`, { signal }),
  completeSignup: (companyName: string) =>
    apiRequest<CurrentUser>("POST", `${API}/auth/signup/external`, { body: { companyName } }),
  sessions: ({ signal }: Signal = {}) => apiRequest<SessionInfo[]>("GET", `${API}/auth/sessions`, { signal }),
  revokeSession: (id: string) => apiRequest<void>("DELETE", `${API}/auth/sessions/${encodeURIComponent(id)}`),
  revokeOtherSessions: () => apiRequest<void>("POST", `${API}/auth/sessions/revoke-others`),
  members: ({ signal }: Signal = {}) => apiRequest<Member[]>("GET", `${API}/members`, { signal }),
  changeMemberRole: (userId: string, role: Role) =>
    apiRequest<Member>("PATCH", `${API}/members/${encodeURIComponent(userId)}`, { body: { role } }),
  removeMember: (userId: string) =>
    apiRequest<void>("DELETE", `${API}/members/${encodeURIComponent(userId)}`),
  team: ({ signal }: Signal = {}) => apiRequest<TeamMember[]>("GET", `${API}/team`, { signal }),
  invitations: ({ signal }: Signal = {}) => apiRequest<Invitation[]>("GET", `${API}/invitations`, { signal }),
  invite: (email: string, role: Role) =>
    apiRequest<Invitation>("POST", `${API}/invitations`, { body: { email, role } }),
  resendInvitation: (id: string) =>
    apiRequest<void>("POST", `${API}/invitations/${encodeURIComponent(id)}/resend`),
  revokeInvitation: (id: string) =>
    apiRequest<void>("DELETE", `${API}/invitations/${encodeURIComponent(id)}`),
  // O token vai no corpo (POST), não no endereço, para não ficar em log de acesso.
  previewInvitation: (token: string, { signal }: Signal = {}) =>
    apiRequest<InvitationPreview>("POST", `${API}/invitations/preview`, { body: { token }, signal }),
  acceptInvitation: (token: string) =>
    apiRequest<CurrentUser>("POST", `${API}/invitations/accept`, { body: { token } }),
};

/**
 * Endereço que começa o login pelo provedor de identidade: com `intent: "signup"`, o cadastro; com
 * `intent: "switch"`, o provedor pergunta com qual conta entrar, em vez de seguir sozinho com a
 * sessão que já estiver aberta lá. É um link que o navegador abre, não uma chamada: a API leva a
 * pessoa ao provedor e a traz de volta já com o cookie de sessão (o de outra conta sai).
 */
export function externalLoginUrl(
  provider: string,
  options: { returnTo?: string; invite?: string; intent?: "signup" | "switch"; loginHint?: string } = {},
): string {
  const query = new URLSearchParams();
  if (options.returnTo && options.returnTo !== "/") query.set("returnTo", options.returnTo);
  if (options.invite) query.set("invite", options.invite);
  if (options.intent) query.set("intent", options.intent);
  if (options.loginHint) query.set("loginHint", options.loginHint);
  const search = query.size > 0 ? `?${query.toString()}` : "";
  return apiUrl(`${API}/auth/external/${encodeURIComponent(provider)}/start${search}`);
}
