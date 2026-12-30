import type { ReactNode } from "react";
import { TrendBadge } from "@foundation/ui/composed/trend-badge";
import { compare, formatCurrency, formatNumber, formatRate, type ReportMetric } from "./numbers";

const DASH = <span className="text-muted-foreground">—</span>;

// Zero vira traço apagado: numa tabela cheia, o que importa é onde houve movimento.
export const countCell = (value: number): ReactNode => (value ? formatNumber(value) : DASH);
export const moneyCell = (value: number | null): ReactNode => (value ? formatCurrency(value) : DASH);
export const rateCell = (value: number | null): ReactNode => (value ? formatRate(value) : DASH);

/** O que pede ação (paradas, atrasadas): só ganha cor quando há algo. */
export const alertCell = (value: number): ReactNode =>
  value ? <span className="text-warning">{formatNumber(value)}</span> : DASH;

/** Um número da tabela com a variação embaixo. Sem nada nos dois períodos, o traço já diz tudo. */
export function withChange(
  shown: ReactNode,
  metric: ReportMetric,
  options?: Parameters<typeof compare>[1],
): ReactNode {
  const change = metric.current || metric.previous ? compare(metric, options) : null;
  return change ? (
    <span className="grid justify-items-end">
      {shown}
      <TrendBadge direction={change.direction} tone={change.tone} className="text-xs">
        {change.short}
      </TrendBadge>
    </span>
  ) : (
    shown
  );
}
