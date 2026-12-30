import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { exampleNotice } from "@foundation/testing/notifications";
import { renderApp, findScreenTitle } from "@/test/render";
import { backend } from "@/test/server";

const bell = (name: string | RegExp = /^Avisos/) => screen.findByRole("button", { name });

// O texto e o caminho vêm escritos pelo servidor (AppNotificationRenderer): a tela só mostra e leva.
const joinedTeam = () =>
  exampleNotice({
    kind: "member.joined",
    topic: "team",
    target: "app/member/0199a000-0000-7000-8000-0000000000e1",
    title: "Bia Lima entrou na equipe",
    path: "/team",
  });

describe("avisos", () => {
  it("o sino mostra os não lidos e o aviso leva para onde o servidor diz", async () => {
    const notice = joinedTeam();
    backend.notifications = [notice];
    const app = renderApp("/");

    await app.user.click(await bell("Avisos, 1 não lido"));
    // A lista do sino aparece depois do clique e da consulta: com a máquina ocupada (build junto), passa
    // do 1 s padrão do findBy.
    const list = await screen.findByRole("list", { name: "Avisos" }, { timeout: 3000 });
    await app.user.click(within(list).getByRole("link", { name: /Bia Lima entrou na equipe/ }));

    expect(await findScreenTitle("Equipe")).toBeInTheDocument();
    await waitFor(() => expect(backend.notifications[0]?.readAt).not.toBeNull());
  });

  it("um aviso novo pelo stream sobe o número e anuncia, com atalho para abrir", async () => {
    const app = renderApp("/");
    await bell("Avisos");

    const notice = joinedTeam();
    backend.notifications = [notice];
    app.fakeStream.emit("notification.created", { notificationId: notice.id });

    expect(await bell("Avisos, 1 não lido")).toBeInTheDocument();
    await app.user.click(await screen.findByRole("button", { name: "Abrir" }));
    expect(await findScreenTitle("Equipe")).toBeInTheDocument();
  });

  it("a central sem avisos explica o que vai aparecer ali", async () => {
    renderApp("/notifications");

    expect(await findScreenTitle("Avisos")).toBeInTheDocument();
    expect(await screen.findByText(/o aviso aparece aqui/)).toBeInTheDocument();
  });
});
