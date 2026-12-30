// O contrato das rotas de identidade da plataforma (`Foundation.Identity.AspNetCore`), igual em
// todo app. O cliente gerado de cada app tem tipos com a mesma forma; estes servem à casca.

/** Papel na empresa. Os da plataforma; o que cada um pode fazer é do app (permissões em `me`). */
export type Role = "Owner" | "Admin" | "Manager" | "Agent";

export type TenantSummary = { id: string; name: string };

/** Uma empresa de que a pessoa participa, para o seletor de empresa. */
export type MembershipSummary = { tenantId: string; tenantName: string; role: Role };

/** Quem está logado: a pessoa, a empresa ativa, as empresas dela e as permissões na ativa. */
export type CurrentUser = {
  id: string;
  name: string;
  email: string;
  emailVerified: boolean;
  role: Role;
  tenant: TenantSummary;
  memberships: MembershipSummary[];
  permissions: string[];
  /** Posição do stream de eventos da empresa no momento da resposta (zero em app sem stream). */
  streamSeq: number;
};

/** Como se entra neste app: o provedor de identidade e a central da conta dele. */
export type AuthOptions = {
  provider: string;
  name: string;
  accountUrl?: string | null;
  homeUrl?: string | null;
};

/** Um app do ecossistema que a pessoa pode abrir (menu de troca de app). */
export type EcosystemApp = {
  /** O id do app no ecossistema. */
  id: string;
  name: string;
  description: string;
  url: string;
  /** "apps" para os apps; o que é de quem cuida da plataforma vem em outro grupo. */
  group: string;
  /** É o app que respondeu. */
  current: boolean;
};

export type EcosystemApps = { apps: EcosystemApp[] };

export type PendingSignup = { provider: string; email?: string | null; name?: string | null };

export type LogoutResult = { redirectUrl?: string | null };

export type SessionInfo = {
  id: string;
  authMethod: string;
  tenantName: string;
  ipAddress?: string | null;
  userAgent?: string | null;
  createdAt: string;
  lastSeenAt: string;
  current: boolean;
};

export type Member = {
  userId: string;
  name: string;
  email: string;
  role: Role;
  joinedAt: string;
  isYou: boolean;
};

export type TeamMember = { id: string; name: string };

export type Invitation = {
  id: string;
  email: string;
  role: Role;
  invitedByName: string;
  createdAt: string;
  expiresAt: string;
  expired: boolean;
};

export type InvitationPreview = {
  companyName: string;
  invitedByName: string;
  email: string;
  role: Role;
  accountExists: boolean;
};
