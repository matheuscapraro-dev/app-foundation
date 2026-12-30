import { type QueryClient } from "@tanstack/react-query";
import {
  announceNotification,
  reactToNotificationEvents,
  type AnnounceOptions,
} from "@foundation/app-shell/notifications/stream";
import { invalidateNotes } from "@foundation/app-shell/notes/api";
import { type StreamDispatcher } from "@/features/stream/dispatcher";

/** A chave do aparelho com a escolha das notificações do navegador. */
export const DESKTOP_NOTIFICATIONS_KEY = "templateapp.desktop-notifications";

/**
 * Os eventos de aviso da plataforma na tela: o sino e a central são relidos (pela casca), e o
 * aviso que acabou de chegar é anunciado (aviso flutuante ou notificação do navegador). O recibo das
 * menções que a pessoa fez andou: as notas na tela são relidas.
 */
export function reactToAppNotificationEvents(
  stream: StreamDispatcher,
  queryClient: QueryClient,
  announce: Omit<AnnounceOptions, "deviceStorageKey">,
): void {
  reactToNotificationEvents(
    (type, listener) => stream.on(type, (event) => listener(event.data)),
    queryClient,
    {
      onCreated: (notificationId) =>
        void announceNotification(queryClient, notificationId, {
          ...announce,
          deviceStorageKey: DESKTOP_NOTIFICATIONS_KEY,
        }),
      onReceiptsChanged: () => void invalidateNotes(queryClient),
    },
  );
}
