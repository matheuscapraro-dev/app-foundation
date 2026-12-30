import type { ReactNode } from "react";
import { cn } from "@foundation/ui/lib/utils";

export type BarListItem = {
  key: string;
  /** O nome da linha (a etapa, o motivo, a origem). */
  label: ReactNode;
  /** O tamanho da barra. */
  value: number;
  /** O que fica escrito à direita (o valor formatado, a quantidade, a porcentagem). */
  detail: ReactNode;
  /** Cor da barra, por token; sem ela, a primeira cor dos gráficos. */
  colorClassName?: string;
};

type BarListProps = {
  /** O que a lista mostra, para leitores de tela. */
  label: string;
  items: readonly BarListItem[];
  /** O valor que enche a barra; sem ele, o maior da lista. */
  max?: number;
  className?: string;
};

/**
 * Barras horizontais com o nome e o número escritos em cada linha: comparação entre poucos itens
 * (motivos de perda, origens, etapas). Uma série só, então sem legenda; os números não dependem da
 * cor nem do tamanho da barra para serem lidos. No celular a barra desce para baixo do nome e ganha
 * a largura toda.
 */
export function BarList({ label, items, max, className }: BarListProps) {
  const full = Math.max(1, max ?? Math.max(0, ...items.map((item) => item.value)));

  return (
    // A lista mora em cartões de larguras variadas: as três colunas entram pelo espaço do próprio
    // bloco (container query), não pelo tamanho da janela.
    <ol
      aria-label={label}
      className={cn(
        "@container grid grid-cols-[minmax(0,1fr)_auto] gap-x-3 gap-y-3 @sm:grid-cols-[minmax(0,10rem)_1fr_auto]",
        className,
      )}
    >
      {items.map((item) => (
        <li key={item.key} className="col-span-full grid grid-cols-subgrid items-center gap-y-1.5 text-sm">
          <span className="truncate font-medium">{item.label}</span>
          <span
            className="col-span-full row-start-2 h-2 overflow-hidden rounded-full bg-muted sm:col-span-1 sm:row-start-auto"
            aria-hidden="true"
          >
            <span
              className={cn(
                "block h-full rounded-full",
                item.colorClassName ?? "bg-chart-1",
                item.value <= 0 && "hidden",
              )}
              style={{ width: `${Math.max((item.value / full) * 100, 2)}%` }}
            />
          </span>
          <span className="text-right text-xs whitespace-nowrap text-muted-foreground tabular-nums">
            {item.detail}
          </span>
        </li>
      ))}
    </ol>
  );
}
