import type { UseQueryResult } from "@tanstack/react-query";
import { ChartColumnIcon, TableIcon } from "lucide-react";
import { useState, type ReactNode } from "react";
import { Button } from "@foundation/ui/components/button";
import {
  Card,
  CardAction,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from "@foundation/ui/components/card";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { cn } from "@foundation/ui/lib/utils";
import { QueryError } from "@foundation/app-shell/components/query-error";

type ReportCardProps<T> = {
  /** A pergunta que o cartão responde ("Por que perdemos?"). */
  title: string;
  description?: ReactNode;
  query: UseQueryResult<T, unknown>;
  /** O que o gráfico mostra; sem `table`, é o conteúdo único. */
  chart: (data: T) => ReactNode;
  /** Os mesmos números em tabela, para ler tudo de uma vez ou com leitor de tela. */
  table?: (data: T) => ReactNode;
  /** Quando não há nada para mostrar, o texto do vazio no lugar do gráfico. */
  emptyText?: (data: T) => string | null;
  /** O que escolhe o conteúdo do cartão: fica à vista também carregando, vazio ou com erro. */
  toolbar?: ReactNode;
  className?: string;
};

/**
 * Um cartão de relatório: título que é a pergunta, o gráfico (ou a tabela, num clique) e os estados
 * de carregando, erro e vazio, por cartão. Um cartão que falha não derruba os outros da tela.
 */
export function ReportCard<T>({
  title,
  description,
  query,
  chart,
  table,
  emptyText,
  toolbar,
  className,
}: ReportCardProps<T>) {
  const [asTable, setAsTable] = useState(false);
  const empty = query.data ? (emptyText?.(query.data) ?? null) : null;

  return (
    <Card className={cn("min-w-0", className)}>
      <CardHeader>
        <CardTitle>{title}</CardTitle>
        {description ? <CardDescription>{description}</CardDescription> : null}
        {table && query.data && !empty ? (
          <CardAction>
            <Button variant="ghost" size="sm" aria-pressed={asTable} onClick={() => setAsTable(!asTable)}>
              {asTable ? (
                <ChartColumnIcon data-icon="inline-start" />
              ) : (
                <TableIcon data-icon="inline-start" />
              )}
              {asTable ? "Ver gráfico" : "Ver tabela"}
            </Button>
          </CardAction>
        ) : null}
      </CardHeader>
      <CardContent className={cn(query.isPlaceholderData && "opacity-60 transition-opacity")}>
        {toolbar ? <div className="mb-4 max-w-full overflow-x-auto">{toolbar}</div> : null}
        {query.isPending ? (
          <div className="grid gap-3" aria-busy="true">
            <Skeleton className="h-40 w-full" />
            <Skeleton className="h-4 w-2/3" />
          </div>
        ) : query.isError ? (
          <QueryError
            error={query.error}
            onRetry={() => void query.refetch()}
            title="Não foi possível carregar este relatório"
          />
        ) : empty ? (
          <p className="rounded-lg bg-muted/50 px-3 py-6 text-center text-sm text-muted-foreground">
            {empty}
          </p>
        ) : asTable && table ? (
          table(query.data)
        ) : (
          chart(query.data)
        )}
      </CardContent>
    </Card>
  );
}
