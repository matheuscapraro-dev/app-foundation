// Os avisos como a plataforma devolve (Foundation.Notifications.AspNetCore, MapFoundationNotifications).
// O texto já vem escrito pelo app no servidor: a tela só mostra.

export type NotificationActor = { id: string; name: string };

export type NotificationItem = {
  id: string;
  kind: string;
  topic: string;
  target: string;
  anchor: string | null;
  title: string;
  body: string | null;
  /** Para onde o aviso leva, relativo ao front do app. */
  path: string;
  actor: NotificationActor | null;
  /** Quantas vezes algo aconteceu no alvo desde que o aviso nasceu ("3 comentários novos"). */
  count: number;
  createdAt: string;
  lastOccurredAt: string;
  seenAt: string | null;
  readAt: string | null;
  archivedAt: string | null;
};

export type NotificationPage = { items: NotificationItem[]; nextCursor: string | null };

export type NotificationSummary = {
  unread: number;
  unseen: number;
  unreadByTopic: Record<string, number>;
};

export type NotificationTopicPreference = { topic: string; channels: Record<string, boolean> };

export type NotificationPreferences = { topics: NotificationTopicPreference[] };

/** Os canais de fora do app (o sino sempre recebe). */
export const NOTIFICATION_CHANNELS = { email: "email" } as const;
