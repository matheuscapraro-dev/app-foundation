import { useInfiniteQuery, useQuery } from "@tanstack/react-query";
import { BellIcon, CheckCheckIcon, Settings2Icon } from "lucide-react";
import { useMemo } from "react";
import { Button, buttonVariants } from "@foundation/ui/components/button";
import {
  Empty,
  EmptyDescription,
  EmptyHeader,
  EmptyMedia,
  EmptyTitle,
} from "@foundation/ui/components/empty";
import { cn } from "@foundation/ui/lib/utils";
import { QueryError } from "@foundation/app-shell/components/query-error";
import {
  notificationListOptions,
  notificationSummaryOptions,
  useMarkAllNotificationsRead,
} from "@foundation/app-shell/notifications/api";
import { useNotificationsConfig } from "@foundation/app-shell/notifications/config";
import {
  NotificationItem,
  NotificationListSkeleton,
} from "@foundation/app-shell/notifications/notification-item";
import { useNoticeLink } from "@foundation/app-shell/notifications/notice-link";
import { useMarkSeenOnShow } from "@foundation/app-shell/notifications/use-mark-seen";

function FooterLink({ path, label, onNavigate }: { path: string; label: string; onNavigate: () => void }) {
  const link = useNoticeLink(path, onNavigate);
  return (
    <a {...link} className={cn(buttonVariants({ variant: "ghost", size: "sm" }), "w-full")}>
      {label}
    </a>
  );
}

/** Os avisos de quem está logado, do mais novo para o mais antigo (o que o sino abre). */
export function NotificationList({
  onNavigate,
  embedded = false,
}: {
  onNavigate: () => void;
  embedded?: boolean;
}) {
  const config = useNotificationsConfig();
  const notifications = useInfiniteQuery(notificationListOptions());
  const summary = useQuery(notificationSummaryOptions);
  const markAll = useMarkAllNotificationsRead();
  const pages = notifications.data?.pages;
  const items = useMemo(() => pages?.flatMap((page) => page.items) ?? [], [pages]);
  const hasUnread = (summary.data?.unread ?? 0) > 0 || items.some((item) => !item.readAt);
  const settings = useNoticeLink(config.settingsPath, onNavigate);
  useMarkSeenOnShow(items);

  return (
    <section
      aria-labelledby="notifications-title"
      className={cn("flex min-h-0 flex-col", embedded ? "flex-1" : "max-h-[min(32rem,75dvh)]")}
    >
      <header className={cn("flex items-center gap-2 border-b px-4", embedded ? "py-1.5" : "py-2.5")}>
        {/* Dentro das abas do sino, o nome da aba já diz; o título fica para o leitor de tela. */}
        <h2
          id="notifications-title"
          className={cn("flex-1 font-heading text-sm font-semibold", embedded && "sr-only")}
        >
          Avisos
        </h2>
        {embedded ? <span className="flex-1" aria-hidden="true" /> : null}
        <Button
          variant="ghost"
          size="sm"
          disabled={!hasUnread || markAll.isPending}
          onClick={() => markAll.mutate(undefined)}
        >
          <CheckCheckIcon />
          Marcar todos como lidos
        </Button>
        <a
          {...settings}
          className={buttonVariants({ variant: "ghost", size: "icon-sm" })}
          aria-label="Preferências de aviso"
          title="Preferências de aviso"
        >
          <Settings2Icon />
        </a>
      </header>

      <div className="min-h-0 flex-1 overflow-y-auto overscroll-contain">
        {notifications.isPending ? (
          <NotificationListSkeleton />
        ) : notifications.isError ? (
          <div className="p-4">
            <QueryError
              error={notifications.error}
              onRetry={() => void notifications.refetch()}
              title="Não foi possível carregar os avisos"
            />
          </div>
        ) : items.length === 0 ? (
          <Empty className="py-10">
            <EmptyHeader>
              <EmptyMedia variant="icon">
                <BellIcon />
              </EmptyMedia>
              <EmptyTitle>Nada novo por aqui</EmptyTitle>
              <EmptyDescription>{config.emptyDescription}</EmptyDescription>
            </EmptyHeader>
          </Empty>
        ) : (
          <>
            <ul aria-label="Avisos" className="divide-y">
              {items.map((item) => (
                <li key={item.id}>
                  <NotificationItem item={item} onNavigate={onNavigate} />
                </li>
              ))}
            </ul>
            {notifications.hasNextPage ? (
              <div className="flex justify-center p-3">
                <Button
                  variant="outline"
                  size="sm"
                  disabled={notifications.isFetchingNextPage}
                  onClick={() => void notifications.fetchNextPage()}
                >
                  {notifications.isFetchingNextPage ? "Carregando…" : "Ver mais antigos"}
                </Button>
              </div>
            ) : null}
          </>
        )}
      </div>
      <footer
        className={cn("grid gap-1 border-t p-1", config.footerLinks?.length ? "grid-cols-2" : "grid-cols-1")}
      >
        <FooterLink path={config.centerPath} label="Ver todos os avisos" onNavigate={onNavigate} />
        {config.footerLinks?.map((link) => (
          <FooterLink key={link.path} path={link.path} label={link.label} onNavigate={onNavigate} />
        ))}
      </footer>
    </section>
  );
}
