import { getRouteApi } from "@tanstack/react-router";
import { NotificationCenter } from "@foundation/app-shell/notifications/notification-center";
import { notificationsSearchSchema } from "@/features/notifications/topics";

const route = getRouteApi("/app/notifications");

/** A central de avisos (da casca): todos, não lidos e arquivados, com o filtro por tópico na URL. */
export function NotificationsPage() {
  const search = route.useSearch();
  const navigate = route.useNavigate();

  return (
    <NotificationCenter
      search={search}
      description="Tudo o que avisaram você."
      // Trocar de filtro substitui no histórico: o "voltar" sai da central, não desfaz filtro.
      onSearchChange={(patch) =>
        void navigate({
          search: (current) => notificationsSearchSchema.parse({ ...current, ...patch }),
          replace: true,
        })
      }
    />
  );
}
