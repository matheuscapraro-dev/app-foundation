import { cn } from "@foundation/ui/lib/utils";
import { Hint } from "@foundation/ui/composed/hint";
import { niceTicks } from "@foundation/ui/lib/chart-scale";

/** Uma série do gráfico: o nome (na legenda e na dica) e a cor, por token (`bg-chart-1`). */
export type ChartSeries = { key: string; label: string; colorClassName: string };

/** Um ponto do eixo: o rótulo curto embaixo da coluna, o título da dica e o valor de cada série. */
export type ColumnPoint = { key: string; axisLabel: string; title: string; values: Record<string, number> };

type ColumnChartProps = {
  /** O que o gráfico mostra, para leitores de tela (o título do cartão já diz para quem vê). */
  label: string;
  points: readonly ColumnPoint[];
  /** Mais de uma série empilha as colunas e mostra a legenda. No máximo quatro. */
  series: readonly ChartSeries[];
  /** O valor por extenso, na dica (ex.: "R$ 1.250,00"). */
  formatValue: (value: number) => string;
  /** O valor curto, no eixo (ex.: "R$ 1,2 mil"). Sem ele, o mesmo da dica. */
  formatAxis?: (value: number) => string;
  /** Quantidades (conversas, vendas): o eixo só tem números inteiros. */
  integers?: boolean;
  className?: string;
};

/** Quantos rótulos cabem embaixo, no máximo; o resto fica só na dica. */
const MAX_AXIS_LABELS = 8;

/**
 * Colunas no tempo (uma por dia, semana ou mês), empilhadas quando há mais de uma série. Feito com
 * HTML e os tokens de cor do tema, sem biblioteca de gráficos: as telas de relatório só usam barras,
 * e assim o gráfico pesa quase nada e segue o tema claro, escuro e o da marca.
 *
 * Cada coluna recebe foco (Tab) e mostra a dica com os valores; o leitor de tela ouve o mesmo texto.
 * Para ler tudo de uma vez, a tela oferece a tabela ao lado.
 */
export function ColumnChart({
  label,
  points,
  series,
  formatValue,
  formatAxis = formatValue,
  integers = false,
  className,
}: ColumnChartProps) {
  const totals = points.map((point) => series.reduce((sum, item) => sum + (point.values[item.key] ?? 0), 0));
  const ticks = niceTicks(Math.max(0, ...totals), { integers });
  const top = ticks.at(-1) ?? 1;
  const labelEvery = Math.max(1, Math.ceil(points.length / MAX_AXIS_LABELS));

  return (
    <figure className={cn("grid gap-3", className)} aria-label={label}>
      <div className="grid grid-cols-[auto_minmax(0,1fr)] gap-x-2">
        {/* Eixo dos valores: só as marcas redondas, à esquerda, discretas. */}
        <div
          className="relative h-48 text-right text-xs text-muted-foreground tabular-nums"
          aria-hidden="true"
        >
          {/* As marcas ficam soltas (absolutas); este espaço invisível dá a largura da maior. */}
          <span className="invisible block h-0 overflow-hidden whitespace-nowrap">
            {ticks
              .map((tick) => formatAxis(tick))
              .reduce((longest, text) => (text.length > longest.length ? text : longest), "")}
          </span>
          {ticks.map((tick) => (
            <span
              key={tick}
              className="absolute right-0 block translate-y-1/2 whitespace-nowrap"
              style={{ bottom: `${(tick / top) * 100}%` }}
            >
              {formatAxis(tick)}
            </span>
          ))}
        </div>

        <div className="relative h-48">
          {ticks.map((tick) => (
            <span
              key={tick}
              aria-hidden="true"
              className={cn(
                "absolute inset-x-0 border-t",
                tick === 0 ? "border-border" : "border-dashed border-border/50",
              )}
              style={{ bottom: `${(tick / top) * 100}%` }}
            />
          ))}

          <ol className="absolute inset-0 flex items-end gap-0.5 sm:gap-1">
            {points.map((point) => {
              const description = describePoint(point, series, formatValue);
              return (
                <li key={point.key} className="flex h-full min-w-0 flex-1 justify-center">
                  <Hint label={<PointHint point={point} series={series} formatValue={formatValue} />}>
                    {/* A área de toque é a coluna inteira, não só a barra: acha-se o ponto sem mirar. */}
                    <button
                      type="button"
                      aria-label={description}
                      className="group flex h-full w-full max-w-10 cursor-default flex-col-reverse gap-0.5 rounded-sm outline-none focus-visible:ring-3 focus-visible:ring-ring/50"
                    >
                      {series.map((item, position) => {
                        const value = point.values[item.key] ?? 0;
                        if (value <= 0) return null;
                        const isTop = series
                          .slice(position + 1)
                          .every((next) => (point.values[next.key] ?? 0) <= 0);
                        return (
                          <span
                            key={item.key}
                            className={cn(
                              "block w-full shrink-0 transition-opacity group-hover:opacity-80",
                              item.colorClassName,
                              isTop && "rounded-t-[4px]",
                            )}
                            style={{ height: `${(value / top) * 100}%` }}
                          />
                        );
                      })}
                    </button>
                  </Hint>
                </li>
              );
            })}
          </ol>
        </div>

        <span aria-hidden="true" />
        <div className="@container flex gap-0.5 text-xs text-muted-foreground sm:gap-1" aria-hidden="true">
          {/* O rótulo fica centrado na coluna, mas pode passar da largura dela: só um a cada tantos aparece.
              No gráfico estreito (celular), metade deles, para um não encostar no outro. */}
          {points.map((point, index) => (
            <span key={point.key} className="relative h-4 min-w-0 flex-1">
              {index % labelEvery === 0 ? (
                <span
                  className={cn(
                    "absolute left-1/2 -translate-x-1/2 whitespace-nowrap",
                    (index / labelEvery) % 2 === 1 &&
                      points.length > MAX_AXIS_LABELS / 2 &&
                      "hidden @sm:block",
                  )}
                >
                  {point.axisLabel}
                </span>
              ) : null}
            </span>
          ))}
        </div>
      </div>

      {series.length > 1 ? <ChartLegend series={series} /> : null}
    </figure>
  );
}

/** A legenda: o ponto de cor e o nome de cada série, em texto comum (a cor nunca é a única pista). */
export function ChartLegend({ series }: { series: readonly ChartSeries[] }) {
  return (
    <ul className="flex flex-wrap gap-x-4 gap-y-1 text-xs text-muted-foreground" aria-label="Legenda">
      {series.map((item) => (
        <li key={item.key} className="flex items-center gap-1.5">
          <span className={cn("size-2.5 rounded-full", item.colorClassName)} aria-hidden="true" />
          {item.label}
        </li>
      ))}
    </ul>
  );
}

function PointHint({
  point,
  series,
  formatValue,
}: {
  point: ColumnPoint;
  series: readonly ChartSeries[];
  formatValue: (value: number) => string;
}) {
  return (
    <span className="grid gap-1">
      <span className="font-medium">{point.title}</span>
      {series.map((item) => (
        <span key={item.key} className="flex items-center gap-1.5 tabular-nums">
          {series.length > 1 ? (
            <span className={cn("size-2 rounded-full", item.colorClassName)} aria-hidden="true" />
          ) : null}
          {series.length > 1 ? `${item.label}: ` : null}
          {formatValue(point.values[item.key] ?? 0)}
        </span>
      ))}
    </span>
  );
}

function describePoint(
  point: ColumnPoint,
  series: readonly ChartSeries[],
  formatValue: (value: number) => string,
): string {
  const values = series.map((item) =>
    series.length > 1
      ? `${item.label}: ${formatValue(point.values[item.key] ?? 0)}`
      : formatValue(point.values[item.key] ?? 0),
  );
  return `${point.title}: ${values.join(", ")}`;
}
