import { setupServer } from "msw/node";
import { afterAll, afterEach, beforeAll, describe, expect, it } from "vitest";
import { recordRequests } from "./api";
import { identityHandlers, TEST_END_SESSION, type IdentityState } from "./identity";

const owner = {
  id: "11111111-1111-1111-1111-111111111111",
  name: "Ana Dona",
  email: "ana@exemplo.test",
  emailVerified: true,
  role: "Owner" as const,
  tenant: { id: "22222222-2222-2222-2222-222222222222", name: "Oficina Norte" },
  memberships: [
    { tenantId: "22222222-2222-2222-2222-222222222222", tenantName: "Oficina Norte", role: "Owner" as const },
    { tenantId: "33333333-3333-3333-3333-333333333333", tenantName: "Oficina Sul", role: "Agent" as const },
  ],
  permissions: ["orders:read", "users:manage"],
  streamSeq: 0,
};

const state: IdentityState = {
  me: owner,
  sessions: [],
  members: [],
  invitations: [],
  invitationLinks: {},
  pendingSignup: null,
};

const server = setupServer(
  ...identityHandlers(state, {
    rolePermissions: {
      Owner: owner.permissions,
      Admin: owner.permissions,
      Manager: ["orders:read"],
      Agent: ["orders:read"],
    },
  }),
);
const recorder = recordRequests(server);

beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterEach(() => {
  state.me = owner;
  recorder.clear();
});
afterAll(() => server.close());

const call = (method: string, path: string, body?: unknown) =>
  fetch(`http://localhost${path}`, {
    method,
    headers: body ? { "Content-Type": "application/json" } : undefined,
    body: body ? JSON.stringify(body) : undefined,
  });

describe("identidade de mentira", () => {
  it("troca de empresa com o papel e as permissões de lá, e registra o pedido", async () => {
    const switched = await (
      await call("POST", "/api/v1/auth/switch-tenant", { tenantId: "33333333-3333-3333-3333-333333333333" })
    ).json();

    expect(switched).toMatchObject({
      role: "Agent",
      tenant: { name: "Oficina Sul" },
      permissions: ["orders:read"],
    });
    await expect
      .poll(() => recorder.requestsTo("POST", "/api/v1/auth/switch-tenant")[0]?.body)
      .toEqual({
        tenantId: "33333333-3333-3333-3333-333333333333",
      });
  });

  it("sem sessão responde 401 no formato da API, e sair aponta o fim da sessão no provedor", async () => {
    expect(await (await call("POST", "/api/v1/auth/logout")).json()).toEqual({
      redirectUrl: TEST_END_SESSION,
    });

    const response = await call("GET", "/api/v1/auth/me");
    expect(response.status).toBe(401);
    expect(await response.json()).toMatchObject({ code: "auth.not_authenticated" });
  });

  it("empresa que não é da pessoa é recusada", async () => {
    const response = await call("POST", "/api/v1/auth/switch-tenant", {
      tenantId: "44444444-4444-4444-4444-444444444444",
    });

    expect(response.status).toBe(403);
    expect(await response.json()).toMatchObject({ code: "auth.tenant_unavailable" });
  });
});
