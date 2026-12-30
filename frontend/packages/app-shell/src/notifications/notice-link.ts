import type { MouseEvent } from "react";
import { useNotificationsConfig } from "@foundation/app-shell/notifications/config";

/** Um link que navega pelo roteador do app, mas continua sendo um link (abrir em outra aba funciona). */
export function useNoticeLink(path: string, onFollow?: () => void) {
  const { navigate } = useNotificationsConfig();
  return {
    href: path,
    onClick: (event: MouseEvent<HTMLAnchorElement>) => {
      if (
        event.defaultPrevented ||
        event.button !== 0 ||
        event.metaKey ||
        event.ctrlKey ||
        event.shiftKey ||
        event.altKey
      ) {
        return;
      }
      event.preventDefault();
      onFollow?.();
      navigate(path);
    },
  };
}
