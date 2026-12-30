import type { InfiniteData, UseInfiniteQueryResult } from "@tanstack/react-query";
import { ScrollTextIcon } from "lucide-react";
import { useMemo } from "react";
import { AuditOperationRow, type AuditEntryActions } from "@foundation/app-shell/audit/audit-operation";
import { groupByDay } from "@foundation/app-shell/audit/model";
import { groupOperations } from "@foundation/app-shell/audit/operations";
import type { AuditDictionary, AuditSlice } from "@foundation/app-shell/audit/types";
import { QueryError } from "@foundation/app-shell/components/query-error";
import { Button } from "@foundation/ui/components/button";
import {
  Empty,
  EmptyDescription,
  EmptyHeader,
  EmptyMedia,
  EmptyTitle,
} from "@foundation/ui/components/empty";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { cn } from "@foundation/ui/lib/utils";

type AuditEntriesProps = {
  trail: UseInfiniteQueryResult<InfiniteData<AuditSlice>>;
  /** O tipo do registro da gaveta (a linha dele não repete de quem é). Sem ele, a tela geral. */
  recordType?: string;
  dictionary: AuditDictionary;
  emptyTitle?: string;
  emptyDescription?: string;
  actions?: AuditEntryActions;
};

/**
 * A trilha de auditoria, uma operação por vez (o que a pessoa fez de uma vez, com o que mudou junto),
 * agrupada por dia, com carregando, erro, vazio e "ver mais antigas": o miolo comum da gaveta de um
 * registro e da tela geral.
 */
export function AuditEntries({
  trail,
  recordType,
  dictionary,
  emptyTitle = "Nenhuma mudança registrada",
  emptyDescription = "A auditoria guarda o que muda a partir do dia em que foi ligada. O que aconteceu antes não aparece aqui.",
  actions,
}: AuditEntriesProps) {
  const pages = trail.data?.pages;
  // Agrupar depois de juntar as fatias: uma operação cortada entre duas fatias aparece inteira.
  const days = useMemo(
    () =>
      groupByDay(
        groupOperations(
          (pages ?? []).flatMap((page) => page.items),
          dictionary,
        ),
      ),
    [pages, dictionary],
  );

  if (trail.isPending) {
    return (
      <div className="grid gap-5" aria-busy="true" aria-label="Carregando a auditoria">
        {[0, 1, 2].map((row) => (
          <div key={row} className="grid grid-cols-[2rem_1fr] gap-3">
            <Skeleton className="size-8 rounded-full" />
            <div className="grid gap-2 pt-1">
              <Skeleton className="h-4 w-2/3" />
              <Skeleton className="h-14 w-full" />
            </div>
          </div>
        ))}
      </div>
    );
  }

  if (trail.isError) {
    return (
      <QueryError
        title="Não foi possível carregar a auditoria"
        error={trail.error}
        onRetry={() => void trail.refetch()}
      />
    );
  }

  if (days.length === 0) {
    return (
      <Empty>
        <EmptyHeader>
          <EmptyMedia variant="icon">
            <ScrollTextIcon />
          </EmptyMedia>
          <EmptyTitle>{emptyTitle}</EmptyTitle>
          <EmptyDescription>{emptyDescription}</EmptyDescription>
        </EmptyHeader>
      </Empty>
    );
  }

  return (
    <div
      className={cn("grid gap-6 transition-opacity", trail.isPlaceholderData && "opacity-60")}
      aria-busy={trail.isPlaceholderData}
    >
      {days.map((day) => (
        <section key={`${day.day}-${day.items[0]?.id}`} aria-label={day.day} className="grid gap-1">
          {/* O `before` cobre o respiro do painel acima do dia preso no topo: sem ele, a linha rolada aparece ali. */}
          <h3 className="sticky top-0 z-10 -mx-1 bg-card px-1 py-1.5 text-xs font-medium tracking-wide text-muted-foreground uppercase before:absolute before:inset-x-0 before:bottom-full before:h-4 before:bg-card">
            {day.day}
          </h3>
          <ol className="grid">
            {day.items.map((operation) => (
              <AuditOperationRow
                key={operation.id}
                operation={operation}
                recordType={recordType}
                dictionary={dictionary}
                actions={actions}
              />
            ))}
          </ol>
        </section>
      ))}
      <div className="grid justify-items-center">
        {trail.hasNextPage ? (
          <Button
            variant="outline"
            size="sm"
            disabled={trail.isFetchingNextPage}
            onClick={() => void trail.fetchNextPage()}
          >
            {trail.isFetchingNextPage ? "Carregando…" : "Ver mais antigas"}
          </Button>
        ) : (
          <p className="text-xs text-muted-foreground">É tudo o que há.</p>
        )}
      </div>
    </div>
  );
}
