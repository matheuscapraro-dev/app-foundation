import type { ReactNode } from "react";
import { cn } from "@foundation/ui/lib/utils";

export type FilterPill<Value extends string> = {
  value: Value;
  label: ReactNode;
  /** Quantos há (os não lidos, os abertos); zero ou nada não mostra o número. */
  count?: number;
  /** O nome que o leitor de tela lê com o número ("Menções, 3 não lidas"). */
  accessibleLabel?: string;
};

type FilterPillsProps<Value extends string> = {
  /** O que o grupo filtra, para leitores de tela ("Tipo de aviso"). */
  label: string;
  value: Value;
  onValueChange: (value: Value) => void;
  options: readonly FilterPill<Value>[];
  className?: string;
};

/**
 * Filtros em pílula, uma escolhida, com o número de cada um ao lado: o jeito de filtrar uma lista por
 * categoria (tipo de aviso, situação da conversa). Rolam para o lado quando não cabem (no celular).
 * Cada pílula é um botão com <c>aria-pressed</c>; para trocar entre duas ou três visões fixas, prefira
 * o <c>SegmentedControl</c>.
 */
export function FilterPills<Value extends string>({
  label,
  value,
  onValueChange,
  options,
  className,
}: FilterPillsProps<Value>) {
  return (
    <div
      role="group"
      aria-label={label}
      className={cn("-mx-1 flex [scrollbar-width:none] gap-1.5 overflow-x-auto px-1 py-0.5", className)}
    >
      {options.map((option) => (
        <FilterPillButton
          key={option.value}
          pressed={option.value === value}
          count={option.count}
          accessibleLabel={option.accessibleLabel}
          onClick={() => onValueChange(option.value)}
        >
          {option.label}
        </FilterPillButton>
      ))}
    </div>
  );
}

/**
 * Uma pílula de filtro sozinha, ligada ou não: para quem monta um grupo com outra regra (várias
 * ligadas ao mesmo tempo, como as categorias de fornecedor). Ponha-a num <c>role="group"</c>.
 */
export function FilterPillButton({
  pressed,
  count = 0,
  accessibleLabel,
  onClick,
  children,
}: {
  pressed: boolean;
  count?: number;
  accessibleLabel?: string;
  onClick: () => void;
  children: ReactNode;
}) {
  return (
    <button
      type="button"
      aria-pressed={pressed}
      aria-label={accessibleLabel}
      onClick={onClick}
      className={cn(
        "inline-flex h-8 shrink-0 items-center gap-1.5 rounded-full px-3 text-sm transition-colors outline-none focus-visible:ring-3 focus-visible:ring-ring/50 pointer-coarse:h-10",
        pressed
          ? "bg-primary/10 font-semibold text-primary"
          : "bg-muted text-muted-foreground hover:bg-muted/70 hover:text-foreground",
      )}
    >
      {children}
      {count > 0 ? (
        <span
          aria-hidden={accessibleLabel ? true : undefined}
          className={cn(
            "min-w-5 rounded-full px-1.5 text-center text-xs leading-5 font-semibold tabular-nums",
            pressed ? "bg-primary text-primary-foreground" : "bg-background text-foreground",
          )}
        >
          {count > 99 ? "99+" : count}
        </span>
      ) : null}
    </button>
  );
}
