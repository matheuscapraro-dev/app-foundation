import { screen, waitFor } from "@testing-library/react";
import { hashKey } from "@tanstack/react-query";
import { describe, expect, it, vi } from "vitest";
import { http } from "msw";
import { authOptionsOptions } from "@foundation/app-shell/identity/queries";
import { leaveApp } from "@foundation/app-shell/lib/navigation";
import { HOME_URL, OWNER } from "@/test/data";
import { findScreenTitle, renderApp } from "@/test/render";
import { backend, END_SESSION, problem, requestsTo, server } from "@/test/server";

describe("sem sessão: entrar pelo provedor de identidade", () => {
  it("o login leva direto ao provedor, guardando para onde a pessoa ia", async () => {
    backend.me = null;
    const app = renderApp("/team?x=1");

    expect(await screen.findByText("Levando você para o provedor de identidade…")).toBeInTheDocument();
    expect(app.location()).toBe("/login?redirect=%2Fteam%3Fx%3D1");
    await waitFor(() =>
      expect(leaveApp).toHaveBeenCalledWith(
        "/api/v1/auth/external/foundation/start?returnTo=%2Fteam%3Fx%3D1",
      ),
    );
    expect(screen.queryByLabelText("Senha")).not.toBeInTheDocument();
  });

  it("não segue um destino de fora do app", async () => {
    backend.me = null;
    renderApp("/login?redirect=%2F%2Fevil.test");

    await waitFor(() => expect(leaveApp).toHaveBeenCalledWith("/api/v1/auth/external/foundation/start"));
  });

  it("com erro na volta do provedor, fica parado mostrando o erro e não entra em ciclo", async () => {
    backend.me = null;
    renderApp("/login?error=auth.no_membership");

    expect(
      await screen.findByText(
        "Sua conta não está ligada a nenhuma empresa. Peça um convite a quem administra a sua empresa.",
      ),
    ).toBeInTheDocument();
    // Parado, o botão pergunta com qual conta entrar: seguir com a sessão aberta repetiria o erro.
    expect(screen.getByRole("link", { name: "Entrar com provedor de identidade" })).toHaveAttribute(
      "href",
      "/api/v1/auth/external/foundation/start?intent=switch",
    );
    expect(leaveApp).not.toHaveBeenCalled();
  });

  it("um código desconhecido vira uma mensagem genérica, sem detalhe técnico", async () => {
    backend.me = null;
    renderApp("/login?error=coisa.estranha");

    expect(await screen.findByText("Não foi possível concluir o login. Tente de novo.")).toBeInTheDocument();
  });

  it("quem teve a sessão encerrada (saiu em outro app) não volta ao provedor sozinho", async () => {
    backend.me = null;
    renderApp("/login?reason=expired");

    expect(await screen.findByText("Sua sessão terminou. Entre de novo para continuar.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Entrar com provedor de identidade" })).toBeInTheDocument();
    expect(leaveApp).not.toHaveBeenCalled();
  });

  it("quem acabou de sair não entra de novo sozinho, e escolhe a conta ao entrar", async () => {
    backend.me = null;
    renderApp("/login?reason=signed_out");

    expect(await screen.findByText("Você saiu.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Entrar com provedor de identidade" })).toHaveAttribute(
      "href",
      "/api/v1/auth/external/foundation/start?intent=switch",
    );
    expect(leaveApp).not.toHaveBeenCalled();
  });

  it('quem entrou mas não está em nenhuma empresa vê "sem acesso", com outra conta e os apps', async () => {
    backend.me = null;
    renderApp("/no-access");

    expect(await screen.findByText("Você ainda não tem acesso")).toBeInTheDocument();
    expect(await screen.findByRole("link", { name: "Entrar com outra conta" })).toHaveAttribute(
      "href",
      "/api/v1/auth/external/foundation/start?intent=switch",
    );
    expect(await screen.findByRole("link", { name: "Ver meus apps" })).toHaveAttribute("href", HOME_URL);
    expect(leaveApp).not.toHaveBeenCalled();
  });

  it("criar conta abre o cadastro do provedor", async () => {
    backend.me = null;
    renderApp("/register");

    await waitFor(() =>
      expect(leaveApp).toHaveBeenCalledWith("/api/v1/auth/external/foundation/start?intent=signup"),
    );
    expect(screen.queryByLabelText("Nome da empresa")).not.toBeInTheDocument();
  });
});

describe("com sessão", () => {
  it("quem já está logado não vê a tela de login", async () => {
    const app = renderApp("/login");

    expect(await findScreenTitle(/Olá, Ana/)).toBeInTheDocument();
    expect(app.location()).toBe("/");
  });

  it("sair encerra a sessão do app e a do provedor, sem passar pela tela de login antes", async () => {
    const app = renderApp("/team");
    await screen.findByText("Bia Lima");

    await app.user.click(screen.getByRole("button", { name: `Conta de ${OWNER.name}` }));
    await app.user.click(await screen.findByRole("menuitem", { name: "Sair" }));

    await waitFor(() => expect(leaveApp).toHaveBeenCalledWith(END_SESSION));
    expect(requestsTo("POST", "/api/v1/auth/logout")).toHaveLength(1);
    expect(app.location()).toBe("/team");
  });

  it("trocar de conta leva ao provedor para escolher a conta", async () => {
    const app = renderApp("/team");
    await screen.findByText("Bia Lima");

    await app.user.click(screen.getByRole("button", { name: `Conta de ${OWNER.name}` }));
    await app.user.click(await screen.findByRole("menuitem", { name: "Trocar de conta" }));

    expect(leaveApp).toHaveBeenCalledWith("/api/v1/auth/external/foundation/start?intent=switch");
  });

  it("sem endereço de saída do provedor, sai e esvazia o cache", async () => {
    server.use(http.post("*/api/v1/auth/logout", () => Response.json({ redirectUrl: null })));
    const app = renderApp("/team");
    await screen.findByText("Bia Lima");
    backend.me = null;

    await app.user.click(screen.getByRole("button", { name: `Conta de ${OWNER.name}` }));
    await app.user.click(await screen.findByRole("menuitem", { name: "Sair" }));

    await waitFor(() => expect(app.location()).toMatch(/^\/login/));
    // As opções de login (que a tela de login carrega) não são dado de ninguém.
    const optionsHash = hashKey(authOptionsOptions.queryKey);
    expect(
      app.queryClient.getQueryCache().findAll({
        predicate: (query) => query.state.data !== undefined && query.queryHash !== optionsHash,
      }),
    ).toHaveLength(0);
  });

  it("sessão recusada no meio do uso leva ao login com aviso e guarda onde a pessoa estava", async () => {
    const app = renderApp("/team");
    await screen.findByText("Bia Lima");

    // A sessão foi revogada no servidor; a próxima chamada da tela (a equipe relida) volta 401.
    backend.me = null;
    await app.queryClient.invalidateQueries();

    expect(await screen.findByText("Sua sessão terminou. Entre de novo para continuar.")).toBeInTheDocument();
    await waitFor(() => expect(app.location()).toMatch(/^\/login\?reason=expired&redirect=%2Fteam/));
    expect(vi.mocked(leaveApp)).not.toHaveBeenCalled();
  });

  it("endereço que não existe mostra a tela de não encontrado", async () => {
    renderApp("/nao-existe");

    expect(await screen.findByText("Página não encontrada")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Ir para o início" })).toHaveAttribute("href", "/");
  });

  it("API fora do ar mostra erro com opção de tentar de novo", async () => {
    server.use(
      http.get("*/api/v1/auth/me", () => problem(503, "server.unavailable", "Serviço indisponível.")),
    );
    const app = renderApp("/");

    expect(await screen.findByText("Não conseguimos carregar esta tela")).toBeInTheDocument();
    expect(screen.getByText("Código de suporte:")).toBeInTheDocument();

    server.resetHandlers();
    await app.user.click(screen.getByRole("button", { name: "Tentar de novo" }));

    expect(await findScreenTitle(/Olá, Ana/)).toBeInTheDocument();
  });
});
