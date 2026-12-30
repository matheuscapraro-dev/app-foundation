import { http, HttpResponse } from "msw";
import type {
  NotificationItem,
  NotificationPreferences,
  NotificationTopicPreference,
} from "@foundation/app-shell/notifications/types";
import { noContent, problem, unauthenticated } from "@foundation/testing/api";

/**
 * O estado dos avisos na API de mentira. O app passa o objeto de estado dele (com estes campos), para as
 * provas seguirem mudando `backend.notifications` e `backend.me = null` como sempre.
 */
export interface NotificationsState {
  /** Quem está logado; `null` = sem sessão (as rotas respondem 401). */
  me: unknown;
  notifications: NotificationItem[];
  notificationPreferences: NotificationPreferences;
}

/** As preferências como o servidor devolve de início: cada tópico com os canais de fora do app ligados. */
export function defaultNotificationPreferences(
  topics: readonly string[],
  channels: readonly string[] = ["email"],
): NotificationPreferences {
  return {
    topics: topics.map((topic) => ({
      topic,
      channels: Object.fromEntries(channels.map((channel) => [channel, true])),
    })),
  };
}

/** Um aviso já escrito pelo servidor, ainda não visto nem lido. */
export function exampleNotice(
  overrides: Partial<NotificationItem> &
    Pick<NotificationItem, "kind" | "topic" | "target" | "title" | "path">,
): NotificationItem {
  const now = new Date().toISOString();
  return {
    id: crypto.randomUUID(),
    anchor: null,
    body: null,
    actor: null,
    count: 1,
    createdAt: now,
    lastOccurredAt: now,
    seenAt: null,
    readAt: null,
    archivedAt: null,
    ...overrides,
  };
}

/**
 * As rotas de avisos da plataforma (`MapFoundationNotifications`) na API de mentira: a lista em páginas, o
 * resumo do sino, ler, não lido, arquivar, ler todos de um tópico ou alvo, vistos e as preferências.
 */
export function notificationHandlers(state: NotificationsState) {
  const change = (id: string, apply: (notice: NotificationItem) => void) => {
    if (!state.me) return unauthenticated();
    const notice = state.notifications.find((item) => item.id === id);
    if (!notice) return problem(404, "notifications.not_found", "Aviso não encontrado.");
    apply(notice);
    return noContent();
  };

  return [
    http.get("*/api/v1/notifications/summary", () => {
      if (!state.me) return unauthenticated();
      const unread = state.notifications.filter((item) => !item.readAt && !item.archivedAt);
      const unreadByTopic: Record<string, number> = {};
      for (const item of unread) unreadByTopic[item.topic] = (unreadByTopic[item.topic] ?? 0) + 1;
      return HttpResponse.json({
        unread: unread.length,
        unseen: unread.filter((item) => !item.seenAt).length,
        unreadByTopic,
      });
    }),

    http.post("*/api/v1/notifications/:id/read", ({ params }) =>
      change(params.id as string, (notice) => {
        notice.readAt ??= new Date().toISOString();
      }),
    ),

    http.post("*/api/v1/notifications/:id/unread", ({ params }) =>
      change(params.id as string, (notice) => {
        notice.readAt = null;
        notice.archivedAt = null;
      }),
    ),

    http.post("*/api/v1/notifications/:id/archive", ({ params }) =>
      change(params.id as string, (notice) => {
        const now = new Date().toISOString();
        notice.readAt ??= now;
        notice.archivedAt ??= now;
      }),
    ),

    http.post("*/api/v1/notifications/:id/restore", ({ params }) =>
      change(params.id as string, (notice) => {
        notice.archivedAt = null;
      }),
    ),

    http.get("*/api/v1/notifications", ({ request }) => {
      if (!state.me) return unauthenticated();
      const url = new URL(request.url);
      const limit = Number(url.searchParams.get("limit") ?? 20);
      const offset = Number(url.searchParams.get("cursor") ?? 0);
      const archived = url.searchParams.get("archived") === "true";
      const topic = url.searchParams.get("topic");
      const visible = state.notifications
        .filter((item) => Boolean(item.archivedAt) === archived)
        .filter((item) => url.searchParams.get("unread") !== "true" || !item.readAt)
        .filter((item) => !topic || item.topic === topic);

      return HttpResponse.json({
        items: visible.slice(offset, offset + limit),
        nextCursor: offset + limit < visible.length ? String(offset + limit) : null,
      });
    }),

    // Ler todos (de um tópico) ou os de um alvo (o registro aberto na tela).
    http.post("*/api/v1/notifications/read", async ({ request }) => {
      if (!state.me) return unauthenticated();
      const { topic, target } = (await request.json()) as { topic?: string; target?: string };
      const now = new Date().toISOString();
      for (const notice of state.notifications) {
        if ((!target || notice.target === target) && (!topic || notice.topic === topic))
          notice.readAt ??= now;
      }
      return noContent();
    }),

    // A lista mostrou os avisos: foram vistos.
    http.post("*/api/v1/notifications/seen", async ({ request }) => {
      if (!state.me) return unauthenticated();
      const { ids } = (await request.json()) as { ids: string[] };
      const now = new Date().toISOString();
      for (const notice of state.notifications) if (ids.includes(notice.id)) notice.seenAt ??= now;
      return noContent();
    }),

    http.get("*/api/v1/notifications/preferences", () =>
      state.me ? HttpResponse.json(state.notificationPreferences) : unauthenticated(),
    ),

    http.put("*/api/v1/notifications/preferences", async ({ request }) => {
      if (!state.me) return unauthenticated();
      const { topics } = (await request.json()) as { topics: NotificationTopicPreference[] };
      state.notificationPreferences = {
        topics: state.notificationPreferences.topics.map((current) => {
          const change = topics.find((topic) => topic.topic === current.topic);
          return change ? { ...current, channels: { ...current.channels, ...change.channels } } : current;
        }),
      };
      return HttpResponse.json(state.notificationPreferences);
    }),
  ];
}
