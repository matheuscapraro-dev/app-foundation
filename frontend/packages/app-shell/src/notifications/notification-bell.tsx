import { useQuery } from "@tanstack/react-query";
import { BellIcon } from "lucide-react";
import { useRef, useState } from "react";
import { Button } from "@foundation/ui/components/button";
import { lazyOverlay } from "@foundation/app-shell/components/lazy-overlay";
import { notificationSummaryOptions } from "@foundation/app-shell/notifications/api";
import { bellLabel, unreadBadge } from "@foundation/app-shell/notifications/model";

// O painel (e a lista) só é baixado quando o sino abre, ou quando o ponteiro chega nele: a casca, que
// toda tela carrega, leva só o botão e o número.
const NotificationPanel = lazyOverlay(() =>
  import("@foundation/app-shell/notifications/notification-panel").then((module) => module.NotificationPanel),
);

/**
 * O sino do cabeçalho: o número de avisos novos e, ao abrir, a lista.
 */
export function NotificationBell() {
  const [open, setOpen] = useState(false);
  const anchor = useRef<HTMLButtonElement>(null);
  const summary = useQuery(notificationSummaryOptions);
  const count = summary.data?.unread ?? 0;
  const badge = unreadBadge(count);

  return (
    <>
      <Button
        ref={anchor}
        variant="ghost"
        size="icon-sm"
        className="relative"
        aria-label={bellLabel(count)}
        aria-haspopup="dialog"
        aria-expanded={open}
        onClick={() => setOpen((current) => !current)}
        onPointerEnter={NotificationPanel.preload}
        onFocus={NotificationPanel.preload}
      >
        <BellIcon />
        {badge ? (
          <span
            aria-hidden="true"
            className="absolute -top-1 -right-1 flex h-4 min-w-4 items-center justify-center rounded-full bg-primary px-1 text-[0.625rem] leading-none font-semibold text-primary-foreground tabular-nums ring-2 ring-background"
          >
            {badge}
          </span>
        ) : null}
      </Button>
      <NotificationPanel open={open} onOpenChange={setOpen} anchor={anchor} />
    </>
  );
}
