// Os avisos do app na casca da plataforma (@foundation/app-shell/notifications): os tópicos que o
// servidor registra (AppNotificationKinds), com o texto de cada um, e o filtro da central na URL.
// Regra pura: o roteador, carregado em toda tela, importa só o esquema da busca.
import { z } from "zod";
import type { NotificationTopicConfig } from "@foundation/app-shell/notifications/config";

/**
 * Os tópicos do servidor, na ordem em que aparecem, com o texto do filtro e das preferências. Tipo de
 * aviso novo no servidor com tópico novo entra aqui também.
 */
export const NOTIFICATION_TOPICS: NotificationTopicConfig[] = [
  // A menção nas notas é da plataforma (tipo note.mention, tópico mention).
  {
    topic: "mention",
    label: "Menções",
    description: "Quando alguém marcar você numa nota com @.",
  },
];

export const notificationsSearchSchema = z.object({
  /** Sem nada: todos os que não estão arquivados. */
  status: z.enum(["unread", "archived"]).optional().catch(undefined),
  topic: z.string().min(1).optional().catch(undefined),
});

export type NotificationsSearch = z.infer<typeof notificationsSearchSchema>;

export const NOTIFICATIONS_EMPTY_DESCRIPTION =
  "Quando alguém passar algo para você ou precisar da sua atenção, o aviso aparece aqui.";
