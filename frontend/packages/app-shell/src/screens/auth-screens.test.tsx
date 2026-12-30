import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { leaveApp } from "@foundation/app-shell/lib/navigation";
import { fakeApi, renderScreen, someone } from "@foundation/app-shell/test/render";
import { InviteScreen } from "./invite-screen";
import { LoginScreen } from "./login-screen";
import { NoAccessScreen } from "./no-access-screen";

vi.mock("@foundation/app-shell/lib/navigation", () => ({ leaveApp: vi.fn(), reloadApp: vi.fn() }));

const options = {
  provider: "foundation",
  name: "provedor de identidade",
  accountUrl: null,
  homeUrl: "https://id.exemplo.test/",
};

describe("entrar", () => {
  it("leva sozinho ao provedor de identidade, com a página para onde voltar", async () => {
    fakeApi({ "GET /api/v1/auth/options": options });

    renderScreen(<LoginScreen search={{ redirect: "/pedidos/7" }} description="Acesse o app." />);

    await waitFor(() =>
      expect(leaveApp).toHaveBeenCalledWith("/api/v1/auth/external/foundation/start?returnTo=%2Fpedidos%2F7"),
    );
  });

  it("depois de um erro na volta, para e mostra o motivo, oferecendo escolher outra conta", async () => {
    vi.mocked(leaveApp).mockClear();
    fakeApi({ "GET /api/v1/auth/options": options });

    renderScreen(<LoginScreen search={{ error: "auth.external_cancelled" }} description="Acesse o app." />);

    expect(await screen.findByText("O login foi cancelado.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Entrar com provedor de identidade" })).toHaveAttribute(
      "href",
      "/api/v1/auth/external/foundation/start?intent=switch",
    );
    expect(leaveApp).not.toHaveBeenCalled();
  });
});

describe("sem acesso", () => {
  it("oferece entrar com outra conta e voltar aos apps da pessoa", async () => {
    fakeApi({ "GET /api/v1/auth/options": options });

    renderScreen(<NoAccessScreen />);

    expect(await screen.findByRole("link", { name: "Entrar com outra conta" })).toHaveAttribute(
      "href",
      "/api/v1/auth/external/foundation/start?intent=switch",
    );
    expect(screen.getByRole("link", { name: "Ver meus apps" })).toHaveAttribute(
      "href",
      "https://id.exemplo.test/",
    );
  });
});

describe("convite", () => {
  it("logado com o e-mail convidado, aceita com a conta atual", async () => {
    const calls = fakeApi({
      "GET /api/v1/auth/options": options,
      "POST /api/v1/invitations/preview": {
        companyName: "Oficina Norte",
        invitedByName: "Ana Dona",
        email: "bia@exemplo.test",
        role: "Agent",
        accountExists: true,
      },
      "POST /api/v1/invitations/accept": { ...someone, email: "bia@exemplo.test", role: "Agent" },
    });

    renderScreen(<InviteScreen token="token-do-link" signedInAs="Bia@Exemplo.test" />);

    expect(await screen.findByText("Entrar na Oficina Norte")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Aceitar convite" }));

    await waitFor(() =>
      expect(calls).toContainEqual({
        route: "POST /api/v1/invitations/accept",
        body: { token: "token-do-link" },
      }),
    );
    // O token vai no corpo, nunca no endereço.
    expect(calls.find((call) => call.route === "POST /api/v1/invitations/preview")?.body).toEqual({
      token: "token-do-link",
    });
  });

  it("sem token, avisa que o link está incompleto sem chamar a API", async () => {
    const calls = fakeApi({});

    renderScreen(<InviteScreen token={undefined} signedInAs={null} />);

    expect(await screen.findByText(/link de convite está incompleto/)).toBeInTheDocument();
    expect(calls).toEqual([]);
  });
});
