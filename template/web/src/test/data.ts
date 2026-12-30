// Dados de exemplo das provas: a empresa, quem está logado, a equipe e as sessões.
import type { CurrentUser, Member, SessionInfo } from "@foundation/app-shell/identity/types";

export const OWNER: CurrentUser = {
  id: "0199a000-0000-7000-8000-000000000001",
  name: "Ana Souza",
  email: "ana@example.com",
  emailVerified: true,
  role: "Owner",
  tenant: { id: "0199a000-0000-7000-8000-0000000000aa", name: "Foundation" },
  memberships: [
    { tenantId: "0199a000-0000-7000-8000-0000000000aa", tenantName: "Foundation", role: "Owner" },
  ],
  permissions: ["app:use", "settings:manage", "users:manage", "audit:read"],
  streamSeq: 0,
};

/** Quem só usa o app, para provar que a tela esconde o que a pessoa não pode fazer. */
export const AGENT: CurrentUser = {
  ...OWNER,
  id: "0199a000-0000-7000-8000-000000000002",
  name: "Bia Lima",
  email: "bia@example.com",
  role: "Agent",
  memberships: [
    { tenantId: "0199a000-0000-7000-8000-0000000000aa", tenantName: "Foundation", role: "Agent" },
  ],
  permissions: ["app:use"],
};

/** A central da conta no provedor de identidade de mentira. */
export const ACCOUNT_URL = "https://id.foundation.test/conta";

/** A página inicial do ecossistema no provedor de identidade de mentira. */
export const HOME_URL = "https://id.foundation.test/";

/** A equipe: a Ana (dona, quem está logada) e a Bia. */
export const MEMBERS: Member[] = [
  {
    userId: OWNER.id,
    name: OWNER.name,
    email: OWNER.email,
    role: "Owner",
    joinedAt: "2026-09-01T12:00:00Z",
    isYou: true,
  },
  {
    userId: AGENT.id,
    name: AGENT.name,
    email: AGENT.email,
    role: "Agent",
    joinedAt: "2026-09-10T12:00:00Z",
    isYou: false,
  },
];

/** Duas sessões da Ana: este navegador e um celular. */
export const SESSIONS: SessionInfo[] = [
  {
    id: "0199a000-0000-7000-8000-0000000005e1",
    authMethod: "foundation",
    tenantName: "Foundation",
    ipAddress: "200.1.2.3",
    userAgent: "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/140.0 Safari/537.36",
    createdAt: "2026-10-01T12:00:00Z",
    lastSeenAt: "2026-10-04T12:00:00Z",
    current: true,
  },
  {
    id: "0199a000-0000-7000-8000-0000000005e2",
    authMethod: "foundation",
    tenantName: "Foundation",
    ipAddress: "200.9.8.7",
    userAgent: "Mozilla/5.0 (Linux; Android 15) AppleWebKit/537.36 Chrome/140.0 Mobile Safari/537.36",
    createdAt: "2026-10-02T12:00:00Z",
    lastSeenAt: "2026-10-03T12:00:00Z",
    current: false,
  },
];
