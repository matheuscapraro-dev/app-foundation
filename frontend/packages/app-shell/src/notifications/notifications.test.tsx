import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { fakeApi, renderScreen } from "@foundation/app-shell/test/render";
import { NotificationsContext, type NotificationsConfig } from "./config";
import { bellLabel, emptyCenterText, timeAgo, topicAccessibleLabel, unreadBadge } from "./model";
import { NotificationCenter } from "./notification-center";
import { NotificationSettings } from "./notification-settings";
import type { NotificationItem, NotificationPage } from "./types";

function config(navigate = vi.fn()): NotificationsConfig {
  return {
    topics: [
      { topic: "assignment", label: "Para você", description: "Quando passarem uma tarefa para você." },
      { topic: "mention", label: "Menções", description: "Quando marcarem você num comentário." },
      { topic: "admin", label: "Administração", description: "Só para quem administra.", visible: false },
    ],
    centerPath: "/notifications",
    settingsPath: "/settings#avisos",
    emptyDescription: "Quando passarem uma tarefa para você, o aviso aparece aqui.",
    navigate,
  };
}

const notice = (patch: Partial<NotificationItem> = {}): NotificationItem => ({
  id: "n1",
  kind: "task.assigned",
  topic: "assignment",
  target: "tasks/task/1",
  anchor: null,
  title: "Bia passou a tarefa T-1 para você",
  body: "Revisar o orçamento",
  path: "/t/1",
  actor: { id: "u2", name: "Bia Lima" },
  count: 1,
  createdAt: new Date().toISOString(),
  lastOccurredAt: new Date().toISOString(),
  seenAt: null,
  readAt: null,
  archivedAt: null,
  ...patch,
});

const page = (...items: NotificationItem[]): NotificationPage => ({ items, nextCursor: null });

describe("regras do sino", () => {
  it("diz quantos avisos novos há, para a tela e para o leitor de tela", () => {
    expect([unreadBadge(0), unreadBadge(7), unreadBadge(120)]).toEqual([null, "7", "99+"]);
    expect([bellLabel(0), bellLabel(1), bellLabel(150)]).toEqual([
      "Avisos",
      "Avisos, 1 não lido",
      "Avisos, mais de 99 não lidos",
    ]);
    expect(topicAccessibleLabel("Menções", 2)).toBe("Menções, 2 não lidos");
  });

  it("diz há quanto tempo, do mais curto à data", () => {
    const now = new Date(2026, 9, 24, 15, 0);
    expect(timeAgo(new Date(2026, 9, 24, 14, 59, 30).toISOString(), now)).toBe("agora");
    expect(timeAgo(new Date(2026, 9, 24, 14, 50).toISOString(), now)).toBe("há 10 min");
    expect(timeAgo(new Date(2026, 9, 24, 10, 0).toISOString(), now)).toBe("há 5 h");
    expect(timeAgo(new Date(2026, 9, 23, 22, 0).toISOString(), now)).toBe("ontem");
  });

  it("explica a lista vazia de cada filtro com o texto do app", () => {
    expect(emptyCenterText("all", undefined, "Texto do app").description).toBe("Texto do app");
    expect(emptyCenterText("unread", "Menções", "x").description).toContain("em menções");
    expect(emptyCenterText("archived", undefined, "x").title).toBe("Nada arquivado");
  });
});

describe("central de avisos", () => {
  it("mostra os avisos escritos pelo app, abre pelo roteador lendo o aviso e filtra pelos tópicos visíveis", async () => {
    const navigate = vi.fn();
    const calls = fakeApi({
      "GET /api/v1/notifications/summary": { unread: 1, unseen: 1, unreadByTopic: { assignment: 1 } },
      "GET /api/v1/notifications": page(notice()),
      "POST /api/v1/notifications/seen": () => ({}),
      "POST /api/v1/notifications/n1/read": () => ({}),
    });
    const onSearchChange = vi.fn();

    renderScreen(
      <NotificationsContext value={config(navigate)}>
        <NotificationCenter search={{}} onSearchChange={onSearchChange} />
      </NotificationsContext>,
    );

    const link = await screen.findByRole("link", { name: /Bia passou a tarefa T-1 para você/ });
    expect(link).toHaveAttribute("href", "/t/1");
    const filters = screen.getByRole("group", { name: "Tipo de aviso" });
    expect(within(filters).getByRole("button", { name: "Para você, 1 não lido" })).toBeInTheDocument();
    expect(within(filters).queryByRole("button", { name: /Administração/ })).not.toBeInTheDocument();
    await waitFor(() => expect(calls.map((call) => call.route)).toContain("POST /api/v1/notifications/seen"));

    await userEvent.click(link);
    expect(navigate).toHaveBeenCalledWith("/t/1");
    await waitFor(() =>
      expect(calls.map((call) => call.route)).toContain("POST /api/v1/notifications/n1/read"),
    );

    await userEvent.click(within(filters).getByRole("button", { name: /Menções/ }));
    expect(onSearchChange).toHaveBeenCalledWith({ topic: "mention" });
  });
});

describe("preferências de aviso", () => {
  it("mostra cada tópico por canal e grava a mudança de um interruptor só", async () => {
    const calls = fakeApi({
      "GET /api/v1/notifications/preferences": {
        topics: [
          { topic: "assignment", channels: { email: true } },
          { topic: "mention", channels: { email: true } },
        ],
      },
      "PUT /api/v1/notifications/preferences": (body) => ({
        body: {
          topics: [
            { topic: "assignment", channels: { email: true } },
            { topic: "mention", channels: { email: false } },
          ],
          sent: body,
        },
      }),
    });

    renderScreen(
      <NotificationsContext value={config()}>
        <NotificationSettings email="ana@exemplo.test" />
      </NotificationsContext>,
    );

    const email = within(await screen.findByRole("region", { name: "Por e-mail" }));
    const mention = await email.findByRole("switch", { name: "Menções" });
    expect(mention).toBeChecked();

    await userEvent.click(mention);

    await waitFor(() =>
      expect(calls.find((call) => call.route === "PUT /api/v1/notifications/preferences")?.body).toEqual({
        topics: [{ topic: "mention", channels: { email: false } }],
      }),
    );
  });
});
