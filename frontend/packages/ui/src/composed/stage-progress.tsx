import { CheckIcon } from "lucide-react";
import { useEffect, useRef, type ReactNode } from "react";
import { cn } from "@foundation/ui/lib/utils";

export type StageProgressStep = {
  id: string;
  label: string;
  /** Uma linha menor sob o nome (ex.: "há 3 dias" na etapa atual). */
  hint?: ReactNode;
};

type StageProgressProps = {
  /** O que a barra mostra, para leitores de tela (ex.: "Etapas do funil"). */
  label: string;
  steps: readonly StageProgressStep[];
  currentId: string;
  /** Leva para a etapa clicada. Sem isso (ou com `disabled`), a barra só mostra. */
  onSelect?: (id: string) => void;
  disabled?: boolean;
  /** O que dizer ao leitor de tela no botão de cada etapa (ex.: (etapa) => `Mover para ${etapa}`). */
  selectLabel?: (label: string) => string;
  className?: string;
};

/**
 * A sequência de etapas de um processo, com as já passadas marcadas e a atual em destaque. Cada
 * etapa é um botão (quando dá para mudar), na ordem do teclado; num espaço estreito a barra rola
 * para o lado em vez de espremer os nomes, e um nome comprido quebra em até duas linhas em vez de
 * ser cortado (ex.: "Liberado para produção" num celular de 390 px).
 */
export function StageProgress({
  label,
  steps,
  currentId,
  onSelect,
  disabled = false,
  selectLabel = (name) => name,
  className,
}: StageProgressProps) {
  const currentIndex = steps.findIndex((step) => step.id === currentId);
  const interactive = onSelect !== undefined && !disabled;
  const list = useRef<HTMLOListElement>(null);

  // Num espaço estreito (celular, com seis etapas) a etapa atual pode começar fora da vista: a
  // barra rola até ela ao montar e sempre que a etapa muda.
  useEffect(() => {
    const current = list.current?.querySelector<HTMLElement>("[aria-current=step]");
    current?.scrollIntoView?.({ inline: "center", block: "nearest" });
  }, [currentId]);

  return (
    <ol
      ref={list}
      aria-label={label}
      data-slot="stage-progress"
      className={cn("flex w-full snap-x [scrollbar-width:thin] gap-1 overflow-x-auto pb-1", className)}
    >
      {steps.map((step, index) => {
        const state = index < currentIndex ? "done" : index === currentIndex ? "current" : "upcoming";
        const content = (
          <>
            <span className="flex items-start gap-1.5 text-xs leading-tight font-medium">
              {state === "done" ? <CheckIcon className="size-3.5 shrink-0" aria-hidden="true" /> : null}
              <span className="line-clamp-2 text-balance break-words" title={step.label}>
                {step.label}
              </span>
            </span>
            {step.hint ? <span className="truncate text-[0.6875rem] opacity-80">{step.hint}</span> : null}
          </>
        );
        const look = cn(
          "flex h-full min-h-10 w-full min-w-28 flex-col items-start justify-center gap-0.5 rounded-md px-3 py-1.5 text-left transition-colors",
          state === "current" && "bg-primary text-primary-foreground shadow-xs",
          state === "done" && "bg-primary/15 text-foreground",
          state === "upcoming" && "bg-muted text-muted-foreground",
        );

        return (
          <li
            key={step.id}
            className="flex-1 snap-start"
            aria-current={state === "current" ? "step" : undefined}
          >
            {interactive && state !== "current" ? (
              <button
                type="button"
                className={cn(
                  look,
                  "outline-none hover:bg-primary/25 focus-visible:ring-3 focus-visible:ring-ring/50 pointer-coarse:min-h-11",
                )}
                aria-label={selectLabel(step.label)}
                onClick={() => onSelect(step.id)}
              >
                {content}
              </button>
            ) : (
              <div className={look}>{content}</div>
            )}
          </li>
        );
      })}
    </ol>
  );
}
