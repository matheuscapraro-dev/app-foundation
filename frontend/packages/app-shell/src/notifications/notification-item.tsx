import type { ReactNode } from "react";
import { Hint } from "@foundation/ui/composed/hint";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { cn } from "@foundation/ui/lib/utils";
import { formatDateTime } from "@foundation/app-shell/lib/dates";
import { initials } from "@foundation/app-shell/lib/text";
import { useMarkNotificationRead } from "@foundation/app-shell/notifications/api";
import { useNoticeLink } from "@foundation/app-shell/notifications/notice-link";
import { timeAgo } from "@foundation/app-shell/notifications/model";
import type { NotificationItem as Notice } from "@foundation/app-shell/notifications/types";

/**
 * Um aviso numa lista (o sino e a central): quem causou, o que o app escreveu, há quanto tempo, com o
 * ponto de não lido. É um link para o que ele aponta; abrir marca como lido. As ações (central) ficam ao
 * lado, fora do link, para não abrir o aviso sem querer.
 */
export function NotificationItem({
  item,
  onNavigate,
  actions,
}: {
  item: Notice;
  onNavigate?: () => void;
  actions?: ReactNode;
}) {
  const markRead = useMarkNotificationRead();
  const unread = !item.readAt;
  const link = useNoticeLink(item.path, () => {
    if (unread) markRead.mutate(item.id);
    onNavigate?.();
  });

  const className = cn(
    "flex min-w-0 flex-1 gap-3 px-4 py-3 text-left transition-colors outline-none hover:bg-accent focus-visible:bg-accent focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-inset pointer-coarse:py-4",
    // Com ações ao lado, o fundo de não lido é da linha inteira (senão a coluna das ações fica em outro tom).
    unread && !actions && "bg-primary/5",
  );

  const body = (
    <a {...link} className={className}>
      <span
        aria-hidden="true"
        className="flex size-8 shrink-0 items-center justify-center rounded-full bg-primary/10 text-xs font-semibold text-primary"
      >
        {initials(item.actor?.name ?? "Aviso")}
      </span>
      <span className="grid min-w-0 flex-1 gap-0.5">
        <span className="text-sm">{item.title}</span>
        {item.body ? <span className="line-clamp-2 text-sm text-muted-foreground">{item.body}</span> : null}
        <Hint label={formatDateTime(item.lastOccurredAt)}>
          <time dateTime={item.lastOccurredAt} className="text-xs text-muted-foreground">
            {timeAgo(item.lastOccurredAt)}
          </time>
        </Hint>
      </span>
      {unread ? (
        <span className="mt-1.5 size-2 shrink-0 rounded-full bg-primary">
          <span className="sr-only">Não lido</span>
        </span>
      ) : null}
    </a>
  );

  if (!actions) return body;

  return (
    <div className={cn("group/notice flex items-stretch", unread && "bg-primary/5")}>
      {body}
      <div className="flex shrink-0 items-start py-2 pr-2">{actions}</div>
    </div>
  );
}

/** O lugar da lista enquanto ela carrega: o formato dos avisos, sem conteúdo. */
export function NotificationListSkeleton() {
  return (
    <div className="grid gap-3 p-4" aria-busy="true" aria-label="Carregando os avisos">
      {[0, 1, 2].map((row) => (
        <div key={row} className="flex gap-3">
          <Skeleton className="size-8 shrink-0 rounded-full" />
          <div className="grid flex-1 gap-1.5">
            <Skeleton className="h-4 w-3/4" />
            <Skeleton className="h-3 w-1/2" />
          </div>
        </div>
      ))}
    </div>
  );
}
