// Os avisos no stream: os eventos que a plataforma publica (o app põe os esquemas no contrato dele) e o
// que cada um faz na tela. O servidor só manda ao dono do aviso: chegar aqui já quer dizer "é seu".
import type { QueryClient } from "@tanstack/react-query";
import { z } from "zod";
import { apiRequest } from "@foundation/app-shell/http/client";
import { notifyInfo } from "@foundation/app-shell/lib/notify";
import { invalidateNotifications, notificationListOptions } from "@foundation/app-shell/notifications/api";
import { showDesktopNotification } from "@foundation/app-shell/notifications/desktop";

/** Os eventos de aviso do stream; o app espalha no contrato dele (`defineStreamContract({ ...app, ...notificationStreamSchemas })`). */
export const notificationStreamSchemas = {
  /** Nasceu (ou somou motivo) um aviso para quem está vendo. */
  "notification.created": z.object({ notificationId: z.string().min(1) }),
  /** Os avisos de quem está vendo mudaram (lidos, vistos, retirados). */
  "notifications.changed": z.object({}),
  /** Avisos que quem está vendo causou andaram (chegaram, foram vistos, lidos): os recibos são relidos. */
  "notification.receipts_changed": z.object({}),
};

export type NotificationStreamType = keyof typeof notificationStreamSchemas;

/** Inscreve um ouvinte num evento do stream do app (o `on` do despachante dele). */
export type SubscribeToStream = (type: NotificationStreamType, listener: (data: unknown) => void) => void;

export type NotificationStreamOptions = {
  /** Nasceu um aviso: quem monta o app decide se e como anunciar (ver `announceNotification`). */
  onCreated?: (notificationId: string) => void;
  /** Os recibos do que a pessoa causou mudaram (as menções que ela fez). */
  onReceiptsChanged?: () => void;
};

/** Liga os eventos de aviso à tela: o sino e as listas são relidos. */
export function reactToNotificationEvents(
  subscribe: SubscribeToStream,
  queryClient: QueryClient,
  { onCreated, onReceiptsChanged }: NotificationStreamOptions = {},
): void {
  subscribe("notification.created", (data) => {
    invalidateNotifications(queryClient);
    const parsed = notificationStreamSchemas["notification.created"].safeParse(data);
    if (parsed.success) onCreated?.(parsed.data.notificationId);
  });
  subscribe("notifications.changed", () => invalidateNotifications(queryClient));
  subscribe("notification.receipts_changed", () => onReceiptsChanged?.());
}

export type AnnounceOptions = {
  /** Onde a pessoa está (caminho e busca): se já olha o que o aviso aponta, ele não interrompe. */
  currentPath: () => string;
  /** Leva até o aviso. */
  navigate: (path: string) => void;
  /** A chave do aparelho com a escolha das notificações do navegador. */
  deviceStorageKey?: string;
};

/**
 * Anuncia um aviso que acabou de chegar, com um atalho para abrir: com a aba à vista, um aviso flutuante;
 * em segundo plano, a notificação do navegador (se a pessoa ligou). Busca a primeira página do sino (a
 * mesma que ele mostra ao abrir) para saber o texto.
 */
export async function announceNotification(
  queryClient: QueryClient,
  notificationId: string,
  { currentPath, navigate, deviceStorageKey }: AnnounceOptions,
): Promise<void> {
  let notice;
  try {
    const data = await queryClient.fetchInfiniteQuery(notificationListOptions());
    notice = data.pages[0]?.items.find((item) => item.id === notificationId);
  } catch {
    // Sem a lista, o sino já mostra o número novo; o anúncio é um extra.
    return;
  }

  if (!notice || currentPath() === notice.path) return;

  const path = notice.path;
  const openIt = () => {
    void apiRequest<void>("POST", `/api/v1/notifications/${notificationId}/read`).finally(() =>
      invalidateNotifications(queryClient),
    );
    navigate(path);
  };
  const description = notice.body ?? undefined;

  if (
    showDesktopNotification(
      { id: notice.id, title: notice.title, body: description, onOpen: openIt },
      deviceStorageKey,
    )
  ) {
    return;
  }

  notifyInfo(notice.title, { id: notice.id, description, action: { label: "Abrir", onClick: openIt } });
}
