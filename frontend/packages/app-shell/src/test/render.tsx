import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
  RouterProvider,
} from "@tanstack/react-router";
import { render } from "@testing-library/react";
import type { ReactNode } from "react";
import { vi } from "vitest";
import { MeContext } from "@foundation/app-shell/identity/session";
import type { CurrentUser } from "@foundation/app-shell/identity/types";

type Handler = (body: unknown) => { status?: number; body?: unknown };

/**
 * Uma API de mentira por rota ("GET /api/v1/auth/options"). Requisição não prevista é erro da prova:
 * a tela não pode chamar o que ninguém esperava.
 */
export function fakeApi(routes: Record<string, Handler | object>) {
  const calls: { route: string; body: unknown }[] = [];
  vi.spyOn(globalThis, "fetch").mockImplementation(async (input, init) => {
    const url = new URL(typeof input === "string" ? input : input.toString(), "http://localhost");
    const route = `${init?.method ?? "GET"} ${url.pathname}`;
    const body = typeof init?.body === "string" ? (JSON.parse(init.body) as unknown) : undefined;
    calls.push({ route, body });
    const handler = routes[route];
    if (!handler) {
      throw new Error(`Requisição não prevista pela prova: ${route}`);
    }
    const reply = typeof handler === "function" ? (handler as Handler)(body) : { body: handler };
    return new Response(reply.body === undefined ? null : JSON.stringify(reply.body), {
      status: reply.status ?? (reply.body === undefined ? 204 : 200),
      headers: { "Content-Type": "application/json" },
    });
  });
  return calls;
}

export const someone: CurrentUser = {
  id: "11111111-1111-1111-1111-111111111111",
  name: "Ana Dona",
  email: "ana@exemplo.test",
  emailVerified: true,
  role: "Owner",
  tenant: { id: "22222222-2222-2222-2222-222222222222", name: "Oficina Norte" },
  memberships: [
    { tenantId: "22222222-2222-2222-2222-222222222222", tenantName: "Oficina Norte", role: "Owner" },
  ],
  permissions: ["users:manage"],
  streamSeq: 0,
};

/** A tela num app mínimo: cache, roteador (para os links) e, se dado, quem está logado. */
export function renderScreen(screen: ReactNode, { me }: { me?: CurrentUser } = {}) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const root = createRootRoute();
  const page = createRoute({
    getParentRoute: () => root,
    path: "/",
    component: () => <MeContext value={me ?? null}>{screen}</MeContext>,
  });
  const other = (path: string) => createRoute({ getParentRoute: () => root, path, component: () => null });
  const router = createRouter({
    routeTree: root.addChildren([page, other("/login"), other("/register")]),
    history: createMemoryHistory({ initialEntries: ["/"] }),
  });

  return {
    queryClient,
    router,
    ...render(
      <QueryClientProvider client={queryClient}>
        <RouterProvider router={router} />
      </QueryClientProvider>,
    ),
  };
}
