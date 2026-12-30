import type { UseQueryResult } from "@tanstack/react-query";
import type { ReactNode } from "react";
import type { MetricExplanation } from "@foundation/ui/composed/metric-formula";
import { SummaryCard } from "@foundation/ui/composed/summary-card";
import { TrendBadge } from "@foundation/ui/composed/trend-badge";
import { useComparedWith } from "./comparison";
import type { Comparison } from "./numbers";

type MetricTileProps<T> = {
  icon: ReactNode;
  label: string;
  query: UseQueryResult<T, unknown>;
  /** O número do período, formatado (ou um `AnimatedNumber`, que rola ao mudar de período). */
  value: (data: T) => ReactNode;
  /** A comparação com o período anterior; vazia quando não há base. */
  comparison?: (data: T) => Comparison | null;
  /** O que aparece no lugar da comparação quando não há ("Sem vendas fechadas"). */
  note?: (data: T) => string | null;
  /** Como o número é calculado, com os números de agora: abre no ⓘ ao lado do rótulo. */
  explain?: (data: T) => MetricExplanation;
};

/** Um indicador do relatório: o número do período e, embaixo, a comparação escrita com o anterior. */
export function MetricTile<T>({ icon, label, query, value, comparison, note, explain }: MetricTileProps<T>) {
  const comparedWith = useComparedWith();
  const data = query.data;
  const compared = data && comparison ? comparison(data) : null;
  const fallback = data && !compared ? (note?.(data) ?? null) : null;

  return (
    <SummaryCard
      icon={icon}
      label={label}
      value={data ? value(data) : null}
      state={query.isPending ? "pending" : query.isError ? "error" : "ready"}
      explain={data && explain ? explain(data) : undefined}
    >
      {compared ? (
        <TrendBadge direction={compared.direction} tone={compared.tone}>
          {comparedWith(compared.text)}
        </TrendBadge>
      ) : fallback ? (
        <p className="text-sm text-muted-foreground">{comparedWith(fallback)}</p>
      ) : null}
    </SummaryCard>
  );
}
