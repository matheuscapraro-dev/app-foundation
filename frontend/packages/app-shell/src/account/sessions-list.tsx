import { useQuery } from "@tanstack/react-query";
import { MonitorSmartphoneIcon } from "lucide-react";
import { Badge } from "@foundation/ui/components/badge";
import { Button } from "@foundation/ui/components/button";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { QueryError } from "@foundation/app-shell/components/query-error";
import { formatDateTime } from "@foundation/app-shell/lib/dates";
import {
  sessionsOptions,
  useRevokeOtherSessions,
  useRevokeSession,
} from "@foundation/app-shell/identity/queries";
import { authMethodLabel, describeDevice } from "@foundation/app-shell/identity/model";

/** Onde a conta está aberta agora. Dá para encerrar uma sessão ou todas menos esta. */
export function SessionsList() {
  const sessions = useQuery(sessionsOptions);
  const revoke = useRevokeSession();
  const revokeOthers = useRevokeOtherSessions();

  if (sessions.isPending) {
    return <Skeleton className="h-24 w-full" />;
  }

  if (sessions.isError) {
    return (
      <QueryError
        error={sessions.error}
        onRetry={() => void sessions.refetch()}
        title="Não foi possível carregar as sessões"
      />
    );
  }

  const others = sessions.data.filter((session) => !session.current);

  return (
    <div className="grid gap-3">
      <ul className="divide-y rounded-lg border bg-card">
        {sessions.data.map((session) => (
          <li key={session.id} className="flex flex-wrap items-center gap-3 p-4">
            <MonitorSmartphoneIcon className="size-4 text-muted-foreground" aria-hidden="true" />
            <span className="grid min-w-0 flex-1 leading-tight">
              <span className="font-medium">{describeDevice(session.userAgent)}</span>
              {/* Em tela estreita o texto quebra de linha em vez de ser cortado. */}
              <span className="text-xs text-muted-foreground @md/page:truncate">
                {session.tenantName} · entrou com {authMethodLabel(session.authMethod).toLowerCase()} · último
                uso {formatDateTime(session.lastSeenAt)}
                {session.ipAddress ? ` · ${session.ipAddress}` : ""}
              </span>
            </span>
            {session.current ? (
              <Badge variant="secondary">Este navegador</Badge>
            ) : (
              <Button
                size="sm"
                variant="outline"
                // Em tela estreita o botão desce para uma linha própria, sem espremer o texto.
                className="basis-full @md/page:basis-auto"
                disabled={revoke.isPending}
                onClick={() => revoke.mutate(session.id)}
              >
                Encerrar
              </Button>
            )}
          </li>
        ))}
      </ul>
      {others.length > 0 ? (
        <div>
          <Button variant="outline" disabled={revokeOthers.isPending} onClick={() => revokeOthers.mutate()}>
            Sair de todos os outros aparelhos
          </Button>
        </div>
      ) : null}
    </div>
  );
}
