import { type KeyboardEvent, type ReactNode } from "react";
import { cn } from "@foundation/ui/lib/utils";

export type OptionListItem<Value extends string> = {
  value: Value;
  label: ReactNode;
  /** Uma linha que diz o que acontece ao escolher ("vira a versão 3", "esperando na lista"). */
  description?: ReactNode;
  /** Ícone à esquerda; recebe a cor do texto. */
  icon?: ReactNode;
  /** Um destaque curto à direita ("Sugerido"). */
  badge?: ReactNode;
};

type OptionListProps<Value extends string> = {
  /** O que o grupo escolhe, para leitores de tela (ex.: "Em que oportunidade"). */
  label: string;
  /** Nulo: nada escolhido ainda (Tab entra na primeira opção). */
  value: Value | null;
  onValueChange: (value: Value) => void;
  options: readonly OptionListItem<Value>[];
  className?: string;
};

/**
 * Escolha única entre opções que precisam de uma linha de explicação, uma embaixo da outra, todas à
 * vista e escolhidas num toque (a oportunidade, o que fazer com um arquivo). Para leitores de tela e
 * teclado é um grupo de rádio, como o `SegmentedControl`: Tab entra na opção marcada e as setas
 * trocam. Para duas ou três opções curtas, prefira o `SegmentedControl`; para muitas, um seletor.
 */
export function OptionList<Value extends string>({
  label,
  value,
  onValueChange,
  options,
  className,
}: OptionListProps<Value>) {
  const focusable = options.some((option) => option.value === value) ? value : (options[0]?.value ?? null);

  // As setas trocam a opção e levam o foco junto, dando a volta nas pontas.
  const onKeyDown = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    const step = ["ArrowDown", "ArrowRight"].includes(event.key)
      ? 1
      : ["ArrowUp", "ArrowLeft"].includes(event.key)
        ? -1
        : 0;
    if (step === 0) {
      return;
    }
    event.preventDefault();

    const next = (index + step + options.length) % options.length;
    onValueChange(options[next]!.value);
    event.currentTarget.parentElement?.querySelectorAll<HTMLElement>('[role="radio"]')[next]?.focus();
  };

  return (
    <div
      role="radiogroup"
      aria-label={label}
      data-slot="option-list"
      className={cn("grid gap-1.5", className)}
    >
      {options.map((option, index) => {
        const checked = option.value === value;
        return (
          <button
            key={option.value}
            type="button"
            role="radio"
            aria-checked={checked}
            data-active={checked ? "" : undefined}
            tabIndex={option.value === focusable ? 0 : -1}
            onClick={() => onValueChange(option.value)}
            onKeyDown={(event) => onKeyDown(event, index)}
            className={cn(
              // No toque a linha cresce: é o que se toca para decidir.
              "flex min-h-11 w-full items-center gap-3 rounded-lg border px-3 py-2 text-left text-sm transition-colors outline-none focus-visible:ring-3 focus-visible:ring-ring/50 pointer-coarse:min-h-13",
              "[&_svg]:size-4 [&_svg]:shrink-0",
              checked ? "border-primary bg-primary/5" : "bg-background hover:bg-muted",
            )}
          >
            {/* O círculo do rádio: marcado, preenchido com a cor principal. */}
            <span
              aria-hidden="true"
              className={cn(
                "grid size-4 shrink-0 place-items-center rounded-full border",
                checked ? "border-primary" : "border-input",
              )}
            >
              {checked ? <span className="size-2 rounded-full bg-primary" /> : null}
            </span>
            {option.icon ? (
              <span aria-hidden="true" className="text-muted-foreground">
                {option.icon}
              </span>
            ) : null}
            <span className="grid min-w-0 flex-1 gap-0.5">
              <span className="truncate font-medium">{option.label}</span>
              {option.description ? (
                <span className="text-xs text-muted-foreground">{option.description}</span>
              ) : null}
            </span>
            {option.badge ? (
              <span className="shrink-0 rounded-full bg-secondary px-2 py-0.5 text-xs text-secondary-foreground">
                {option.badge}
              </span>
            ) : null}
          </button>
        );
      })}
    </div>
  );
}
