// Consultas e ações dos avisos, pelas rotas da plataforma (/api/v1/notifications). Ler, arquivar e voltar
// a não lido mudam a tela na hora (o ponto, o número do sino) e releem depois para ficar igual ao servidor.
import {
  infiniteQueryOptions,
  queryOptions,
  useMutation,
  useQueryClient,
  type InfiniteData,
  type QueryClient,
} from "@tanstack/react-query";
import { apiRequest } from "@foundation/app-shell/http/client";
import type {
  NotificationItem,
  NotificationPage,
  NotificationPreferences,
  NotificationSummary,
  NotificationTopicPreference,
} from "@foundation/app-shell/notifications/types";

const BASE = "/api/v1/notifications";

/** As chaves de cache; os filtros parciais casam com qualquer página ou filtro. */
export const notificationKeys = {
  all: ["notifications"] as const,
  lists: ["notifications", "list"] as const,
  list: (filter: NotificationListFilter) => ["notifications", "list", filter] as const,
  summary: ["notifications", "summary"] as const,
  preferences: ["notifications", "preferences"] as const,
};

export type NotificationListFilter = { unread?: boolean; archived?: boolean; topic?: string; limit: number };

export const BELL_PAGE = 20;

/** O número do sino e as pílulas da central. O stream avisa quando muda. */
export const notificationSummaryOptions = queryOptions({
  queryKey: notificationKeys.summary,
  queryFn: ({ signal }) => apiRequest<NotificationSummary>("GET", `${BASE}/summary`, { signal }),
});

/** Uma lista de avisos em páginas pelo cursor (o sino ou um filtro da central). */
export function notificationListOptions(filter: NotificationListFilter = { limit: BELL_PAGE }) {
  return infiniteQueryOptions({
    queryKey: notificationKeys.list(filter),
    queryFn: ({ pageParam, signal }) => {
      const query = new URLSearchParams({ limit: String(filter.limit) });
      if (filter.unread) query.set("unread", "true");
      if (filter.archived) query.set("archived", "true");
      if (filter.topic) query.set("topic", filter.topic);
      if (pageParam) query.set("cursor", pageParam);
      return apiRequest<NotificationPage>("GET", `${BASE}?${query}`, { signal });
    },
    initialPageParam: undefined as string | undefined,
    getNextPageParam: (last) => last.nextCursor ?? undefined,
  });
}

/** Os avisos mudaram: o sino e as listas abertas são relidos. */
export function invalidateNotifications(queryClient: QueryClient): void {
  void queryClient.invalidateQueries({ queryKey: notificationKeys.summary });
  void queryClient.invalidateQueries({ queryKey: notificationKeys.lists });
}

type Pages = InfiniteData<NotificationPage>;

/** Muda os avisos em todas as listas abertas (o sino e cada filtro da central); nulo tira da lista. */
function useEditEverywhere() {
  const queryClient = useQueryClient();
  return async (edit: (item: NotificationItem) => NotificationItem | null) => {
    await queryClient.cancelQueries({ queryKey: notificationKeys.lists });
    await queryClient.cancelQueries({ queryKey: notificationKeys.summary });
    let newlyRead = 0;
    queryClient.setQueriesData<Pages>({ queryKey: notificationKeys.lists }, (data) =>
      data
        ? {
            ...data,
            pages: data.pages.map((page) => ({
              ...page,
              items: page.items.flatMap((item) => {
                const edited = edit(item);
                if (edited && !item.readAt && edited.readAt) newlyRead += 1;
                return edited ? [edited] : [];
              }),
            })),
          }
        : data,
    );
    if (newlyRead > 0) {
      queryClient.setQueryData<NotificationSummary>(notificationKeys.summary, (data) =>
        data ? { ...data, unread: Math.max(0, data.unread - newlyRead) } : data,
      );
    }
  };
}

function useNoticeAction(
  action: string,
  edit: (item: NotificationItem, id: string) => NotificationItem | null,
  silent = false,
) {
  const queryClient = useQueryClient();
  const editEverywhere = useEditEverywhere();
  return useMutation({
    mutationFn: (id: string) => apiRequest<void>("POST", `${BASE}/${id}/${action}`),
    meta: silent ? { silent: true } : undefined,
    onMutate: (id) => editEverywhere((item) => (item.id === id ? edit(item, id) : item)),
    onSettled: () => invalidateNotifications(queryClient),
  });
}

const now = () => new Date().toISOString();

/** Abrir o aviso o lê; uma falha só deixa o aviso como novo (quem abriu já está indo para lá). */
export const useMarkNotificationRead = () =>
  useNoticeAction("read", (item) => (item.readAt ? item : { ...item, readAt: now() }), true);

export const useMarkNotificationUnread = () =>
  useNoticeAction("unread", (item) => ({ ...item, readAt: null, archivedAt: null }));

/** Arquiva: some da lista na hora (e lê). Quem chama mostra o "Desfazer". */
export const useArchiveNotification = () =>
  useNoticeAction("archive", (item) => (item.archivedAt ? item : null));

/** Tira dos arquivados (o desfazer, ou de dentro de "Arquivados"). */
export const useRestoreNotification = () =>
  useNoticeAction("restore", (item) => (item.archivedAt ? null : item));

/** Lê todos (de um tópico, se dado). */
export function useMarkAllNotificationsRead() {
  const queryClient = useQueryClient();
  const editEverywhere = useEditEverywhere();
  return useMutation({
    mutationFn: (topic: string | undefined) => apiRequest<void>("POST", `${BASE}/read`, { body: { topic } }),
    onMutate: (topic) =>
      editEverywhere((item) =>
        !item.readAt && (!topic || item.topic === topic) ? { ...item, readAt: now() } : item,
      ),
    onSettled: () => invalidateNotifications(queryClient),
  });
}

/** A lista aberta mostrou estes avisos: foram vistos (quem causou fica sabendo). */
export function useMarkNotificationsSeen() {
  // Ninguém pediu isto: uma falha não merece aviso.
  return useMutation({
    mutationFn: (ids: string[]) => apiRequest<void>("POST", `${BASE}/seen`, { body: { ids } }),
    meta: { silent: true },
  });
}

/** Como a pessoa quer receber cada tópico, por canal. */
export const notificationPreferencesOptions = queryOptions({
  queryKey: notificationKeys.preferences,
  queryFn: ({ signal }) => apiRequest<NotificationPreferences>("GET", `${BASE}/preferences`, { signal }),
});

/** Liga ou desliga um canal de um tópico: muda na tela na hora e volta se o servidor recusar. */
export function useUpdateNotificationPreference() {
  const queryClient = useQueryClient();
  const key = notificationKeys.preferences;
  return useMutation({
    mutationFn: (change: NotificationTopicPreference) =>
      apiRequest<NotificationPreferences>("PUT", `${BASE}/preferences`, { body: { topics: [change] } }),
    onMutate: async (change) => {
      await queryClient.cancelQueries({ queryKey: key });
      const previous = queryClient.getQueryData<NotificationPreferences>(key);
      if (previous) {
        queryClient.setQueryData<NotificationPreferences>(key, {
          topics: previous.topics.map((topic) =>
            topic.topic === change.topic
              ? { ...topic, channels: { ...topic.channels, ...change.channels } }
              : topic,
          ),
        });
      }
      return { previous };
    },
    onError: (_error, _change, context) => {
      if (context?.previous) queryClient.setQueryData(key, context.previous);
    },
    onSuccess: (saved) => queryClient.setQueryData(key, saved),
  });
}
