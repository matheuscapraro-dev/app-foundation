import { useInfiniteQuery, useQuery } from "@tanstack/react-query";
import {
  ArchiveIcon,
  ArchiveRestoreIcon,
  BellIcon,
  CheckCheckIcon,
  CheckIcon,
  EllipsisIcon,
  MailIcon,
  Settings2Icon,
} from "lucide-react";
import { useMemo } from "react";
import { Button, buttonVariants } from "@foundation/ui/components/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@foundation/ui/components/dropdown-menu";
import {
  Empty,
  EmptyDescription,
  EmptyHeader,
  EmptyMedia,
  EmptyTitle,
} from "@foundation/ui/components/empty";
import { FilterPills } from "@foundation/ui/composed/filter-pills";
import { Page, PageHeader } from "@foundation/ui/composed/page";
import { SegmentedControl } from "@foundation/ui/composed/segmented-control";
import { groupByDay } from "@foundation/ui/lib/day-groups";
import { QueryError } from "@foundation/app-shell/components/query-error";
import { notifyUndoable } from "@foundation/app-shell/lib/notify";
import {
  notificationListOptions,
  notificationSummaryOptions,
  useArchiveNotification,
  useMarkAllNotificationsRead,
  useMarkNotificationRead,
  useMarkNotificationUnread,
  useRestoreNotification,
} from "@foundation/app-shell/notifications/api";
import {
  topicLabel,
  useNotificationsConfig,
  visibleTopics,
} from "@foundation/app-shell/notifications/config";
import {
  emptyCenterText,
  topicAccessibleLabel,
  type CenterStatus,
} from "@foundation/app-shell/notifications/model";
import { useMarkSeenOnShow } from "@foundation/app-shell/notifications/use-mark-seen";
import {
  NotificationItem,
  NotificationListSkeleton,
} from "@foundation/app-shell/notifications/notification-item";
import { useNoticeLink } from "@foundation/app-shell/notifications/notice-link";
import type { NotificationItem as Notice } from "@foundation/app-shell/notifications/types";

const CENTER_PAGE = 30;

/** O filtro da central, que o app guarda na URL (situação e tópico). */
export type NotificationCenterSearch = { status?: "unread" | "archived"; topic?: string };

/**
 * A central de avisos: todos os avisos de quem está logado, por dia, com os filtros (situação e tópico,
 * com os não lidos de cada um) e o que fazer com cada aviso: abrir, ler ou não lido, arquivar (com
 * desfazer). O stream a mantém em dia. `actions` acrescenta botões ao cabeçalho ("Menções que fiz").
 */
export function NotificationCenter({
  search,
  onSearchChange,
  description,
  actions,
}: {
  search: NotificationCenterSearch;
  onSearchChange: (patch: Partial<NotificationCenterSearch>) => void;
  description?: string;
  actions?: React.ReactNode;
}) {
  const config = useNotificationsConfig();
  const status: CenterStatus = search.status ?? "all";
  const topic = search.topic;
  const summary = useQuery(notificationSummaryOptions);
  const notifications = useInfiniteQuery(
    notificationListOptions({
      limit: CENTER_PAGE,
      unread: status === "unread" || undefined,
      archived: status === "archived" || undefined,
      topic,
    }),
  );
  const markAll = useMarkAllNotificationsRead();
  const pages = notifications.data?.pages;
  const items = useMemo(() => pages?.flatMap((page) => page.items) ?? [], [pages]);
  const groups = useMemo(() => groupByDay(items, (item) => item.lastOccurredAt), [items]);
  const countOf = (value: string | undefined) =>
    value ? (summary.data?.unreadByTopic[value] ?? 0) : (summary.data?.unread ?? 0);
  const unreadHere = countOf(topic);
  // Tópico escondido para a pessoa só aparece se, por algum motivo, houver aviso nele.
  const topics = config.topics.filter(
    (candidate) => visibleTopics(config).includes(candidate) || countOf(candidate.topic) > 0,
  );
  const settings = useNoticeLink(config.settingsPath);
  const empty = emptyCenterText(
    status,
    topic ? topicLabel(config, topic) : undefined,
    config.emptyDescription,
  );
  useMarkSeenOnShow(items);

  return (
    <Page className="max-w-3xl">
      <PageHeader
        title="Avisos"
        description={description}
        actions={
          <>
            <Button
              variant="outline"
              size="sm"
              disabled={unreadHere === 0 || markAll.isPending || status === "archived"}
              onClick={() => markAll.mutate(topic)}
            >
              <CheckCheckIcon />
              {topic ? `Ler todos de ${topicLabel(config, topic).toLowerCase()}` : "Marcar todos como lidos"}
            </Button>
            {actions}
            <a
              {...settings}
              className={buttonVariants({ variant: "ghost", size: "sm" })}
              aria-label="Preferências de aviso"
            >
              <Settings2Icon />
              <span className="hidden @md/page:inline">Preferências</span>
            </a>
          </>
        }
      />

      <div className="grid gap-3">
        <SegmentedControl
          label="Situação dos avisos"
          value={status}
          onValueChange={(value) => onSearchChange({ status: value === "all" ? undefined : value })}
          options={[
            { value: "all", label: "Todos" },
            { value: "unread", label: "Não lidos" },
            { value: "archived", label: "Arquivados" },
          ]}
          className="w-fit max-w-full"
        />
        <FilterPills
          label="Tipo de aviso"
          value={topic ?? "all"}
          onValueChange={(value) => onSearchChange({ topic: value === "all" ? undefined : value })}
          options={[
            {
              value: "all",
              label: "Tudo",
              count: summary.data?.unread,
              accessibleLabel: topicAccessibleLabel("Tudo", summary.data?.unread ?? 0),
            },
            ...topics.map((candidate) => ({
              value: candidate.topic,
              label: candidate.label,
              count: countOf(candidate.topic),
              accessibleLabel: topicAccessibleLabel(candidate.label, countOf(candidate.topic)),
            })),
          ]}
        />
      </div>

      {/* `overflow-clip`, não `hidden`: um contêiner que rola prenderia os cabeçalhos de dia (sticky). */}
      <section aria-label="Avisos" className="min-w-0 overflow-clip rounded-lg border bg-card">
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
          <Empty className="py-14">
            <EmptyHeader>
              <EmptyMedia variant="icon">{status === "archived" ? <ArchiveIcon /> : <BellIcon />}</EmptyMedia>
              <EmptyTitle>{empty.title}</EmptyTitle>
              <EmptyDescription>{empty.description}</EmptyDescription>
            </EmptyHeader>
          </Empty>
        ) : (
          <>
            {groups.map((group) => (
              <section key={group.key} aria-labelledby={`notifications-${group.key}`}>
                <h2
                  id={`notifications-${group.key}`}
                  className="sticky top-(--app-header-height) z-10 border-b bg-card/95 px-4 py-1.5 text-xs font-semibold text-muted-foreground backdrop-blur"
                >
                  {group.label}
                </h2>
                <ul aria-label={group.label} className="divide-y">
                  {group.items.map((item) => (
                    <li key={item.id}>
                      <NotificationItem item={item} actions={<NoticeActions item={item} />} />
                    </li>
                  ))}
                </ul>
              </section>
            ))}
            {notifications.hasNextPage ? (
              <div className="flex justify-center border-t p-3">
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
      </section>
    </Page>
  );
}

/** O que fazer com um aviso: lido ou não lido, arquivar ou tirar dos arquivados. */
function NoticeActions({ item }: { item: Notice }) {
  const read = useMarkNotificationRead();
  const unread = useMarkNotificationUnread();
  const archive = useArchiveNotification();
  const restore = useRestoreNotification();

  return (
    <DropdownMenu>
      <DropdownMenuTrigger
        render={
          <Button
            variant="ghost"
            size="icon-sm"
            aria-label="Ações do aviso"
            className="text-muted-foreground"
          />
        }
      >
        <EllipsisIcon />
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="min-w-52">
        {item.readAt ? (
          <DropdownMenuItem onClick={() => unread.mutate(item.id)}>
            <MailIcon />
            Marcar como não lido
          </DropdownMenuItem>
        ) : (
          <DropdownMenuItem onClick={() => read.mutate(item.id)}>
            <CheckIcon />
            Marcar como lido
          </DropdownMenuItem>
        )}
        {item.archivedAt ? (
          <DropdownMenuItem onClick={() => restore.mutate(item.id)}>
            <ArchiveRestoreIcon />
            Tirar dos arquivados
          </DropdownMenuItem>
        ) : (
          <DropdownMenuItem
            onClick={() =>
              archive.mutate(item.id, {
                onSuccess: () => notifyUndoable("Aviso arquivado.", () => restore.mutate(item.id), 6000),
              })
            }
          >
            <ArchiveIcon />
            Arquivar
          </DropdownMenuItem>
        )}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
