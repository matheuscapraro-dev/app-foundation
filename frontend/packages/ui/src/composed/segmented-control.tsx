import { useRef, type KeyboardEvent, type ReactNode } from "react";
import { useActiveIndicator } from "@foundation/ui/hooks/use-active-indicator";
import { cn } from "@foundation/ui/lib/utils";

export type SegmentedOption<Value extends string> = {
  value: Value;
  label: ReactNode;
};

type SegmentedControlProps<Value extends string> = {
  /** O que o grupo escolhe, para leitores de tela (ex.: "Situação dos negócios"). */
  label: string;
  value: Value;
  onValueChange: (value: Value) => void;
  options: readonly SegmentedOption<Value>[];
  /** Ocupa a largura toda, com as opções do mesmo tamanho (uma linha inteira no celular). */
  stretch?: boolean;
  className?: string;
};

/**
 * Escolha única entre poucas opções, todas à vista (uma visão, um período, uma situação). Para
 * leitores de tela e teclado é um grupo de rádio: Tab entra na opção marcada e as setas trocam.
 * Com mais de quatro ou cinco opções, prefira um seletor.
 */
export function SegmentedControl<Value extends string>({
  label,
  value,
  onValueChange,
  options,
  stretch = false,
  className,
}: SegmentedControlProps<Value>) {
  const ref = useRef<HTMLDivElement>(null);
  // A pílula da opção marcada é uma só e desliza até a escolhida.
  const indicator = useActiveIndicator(ref, value);

  // As setas trocam a opção e levam o foco junto, dando a volta nas pontas.
  const onKeyDown = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    const step = ["ArrowRight", "ArrowDown"].includes(event.key)
      ? 1
      : ["ArrowLeft", "ArrowUp"].includes(event.key)
        ? -1
        : 0;
    if (step === 0) {
      return;
    }
    event.preventDefault();

    const next = (index + step + options.length) % options.length;
    onValueChange(options[next]!.value);
    // Pelas opções, não pelos filhos: a pílula também é filha do grupo.
    event.currentTarget.parentElement?.querySelectorAll<HTMLElement>('[role="radio"]')[next]?.focus();
  };

  return (
    <div
      ref={ref}
      role="radiogroup"
      aria-label={label}
      data-slot="segmented-control"
      className={cn(
        // Nunca passa do pai: com mais opções do que cabem, rola para o lado (sem barra à mostra).
        // Um trilho rebaixado com a opção escolhida em relevo por cima: lê-se como um interruptor,
        // tanto sobre o chão do app quanto dentro de um cartão.
        "relative inline-flex max-w-full [scrollbar-width:none] overflow-x-auto rounded-lg bg-muted p-0.5",
        stretch && "flex w-full",
        className,
      )}
    >
      {indicator ? (
        <span
          aria-hidden="true"
          data-slot="segmented-control-indicator"
          className="pointer-events-none absolute inset-y-0.5 left-0 rounded-md bg-background shadow-xs transition-[translate,width] duration-(--duration-normal) dark:bg-foreground/15"
          style={{ translate: `${indicator.left}px`, width: indicator.width }}
        />
      ) : null}
      {options.map((option, index) => {
        const checked = option.value === value;
        return (
          <button
            key={option.value}
            type="button"
            role="radio"
            aria-checked={checked}
            data-active={checked ? "" : undefined}
            tabIndex={checked ? 0 : -1}
            onClick={() => onValueChange(option.value)}
            onKeyDown={(event) => onKeyDown(event, index)}
            className={cn(
              // No toque a opção cresce (h-8): é o controle que mais se toca na tela do funil.
              // `relative`: fica por cima da pílula, que é o irmão anterior.
              "relative inline-flex h-7 shrink-0 items-center justify-center rounded-md px-2.5 text-[0.8rem] font-medium whitespace-nowrap transition-colors outline-none select-none focus-visible:ring-3 focus-visible:ring-ring/50 pointer-coarse:h-8",
              // Sem esticar, cada opção fica do tamanho do nome (`shrink-0`) e, se não couberem, a fileira rola: encolher
              // deixaria os nomes, que não quebram, um por cima do outro no celular.
              // Esticada, cada opção divide a largura e o texto quebra de linha em vez de sair da
              // pílula (os nomes nas escolhas de mesclagem, por exemplo).
              stretch &&
                "h-auto min-h-7 min-w-0 flex-1 shrink py-0.5 text-center whitespace-normal pointer-coarse:h-auto pointer-coarse:min-h-8",
              checked
                ? "text-foreground"
                : "text-muted-foreground hover:bg-background/60 hover:text-foreground dark:hover:bg-foreground/10",
            )}
          >
            {option.label}
          </button>
        );
      })}
    </div>
  );
}
