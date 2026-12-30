import { useEffect, useState, type ReactNode } from "react";
import { XIcon } from "lucide-react";
import { Button } from "@foundation/ui/components/button";
import {
  Popover,
  PopoverContent,
  PopoverDescription,
  PopoverHeader,
  PopoverTitle,
} from "@foundation/ui/components/popover";

export type CoachmarkLabels = {
  next: string;
  back: string;
  done: string;
  close: string;
  /** "Passo 2 de 4". */
  progress: (step: number, total: number) => string;
};

const DEFAULT_LABELS: CoachmarkLabels = {
  next: "Próximo",
  back: "Voltar",
  done: "Concluir",
  close: "Sair do passeio",
  progress: (step, total) => `Passo ${step} de ${total}`,
};

type CoachmarkProps = {
  /** O elemento que o passo aponta (já na tela). */
  anchor: Element;
  title: ReactNode;
  children: ReactNode;
  /** O número do passo, a partir de 1. */
  step: number;
  total: number;
  onNext: () => void;
  onBack?: () => void;
  /** Esc, "Sair" ou clicar fora: o passeio acaba ali. */
  onClose: () => void;
  labels?: Partial<CoachmarkLabels>;
};

const reducedMotion = () =>
  typeof window !== "undefined" && window.matchMedia?.("(prefers-reduced-motion: reduce)").matches;

/** Acompanha a posição do elemento na tela (rolagem, mudança de tamanho). */
function useRect(element: Element) {
  const [rect, setRect] = useState(() => element.getBoundingClientRect());

  useEffect(() => {
    let frame = 0;
    const update = () => {
      cancelAnimationFrame(frame);
      frame = requestAnimationFrame(() => setRect(element.getBoundingClientRect()));
    };
    const observer = typeof ResizeObserver === "undefined" ? undefined : new ResizeObserver(update);
    observer?.observe(element);
    window.addEventListener("scroll", update, true);
    window.addEventListener("resize", update);
    update();
    return () => {
      cancelAnimationFrame(frame);
      observer?.disconnect();
      window.removeEventListener("scroll", update, true);
      window.removeEventListener("resize", update);
    };
  }, [element]);

  return rect;
}

/**
 * Um passo de um passeio guiado: realça um elemento da tela de verdade e explica ao lado dele, com
 * "Próximo", "Voltar" e "Sair". Não escurece nem trava a tela: clicar fora ou Esc encerram. O
 * realce é só um contorno (não pega cliques), e o elemento rola até ficar à vista. Quem decide os
 * passos, pula os que não estão na tela e devolve o foco no fim é quem usa.
 */
export function Coachmark({
  anchor,
  title,
  children,
  step,
  total,
  onNext,
  onBack,
  onClose,
  labels: custom,
}: CoachmarkProps) {
  const labels = { ...DEFAULT_LABELS, ...custom };
  const rect = useRect(anchor);
  const last = step === total;

  useEffect(() => {
    anchor.scrollIntoView?.({
      block: "center",
      inline: "nearest",
      behavior: reducedMotion() ? "auto" : "smooth",
    });
  }, [anchor]);

  return (
    <>
      <div
        aria-hidden
        data-slot="coachmark-highlight"
        className="pointer-events-none fixed z-50 rounded-lg ring-2 ring-primary ring-offset-2 ring-offset-background transition-[top,left,width,height] duration-(--duration-fast) motion-reduce:transition-none"
        style={{ top: rect.top, left: rect.left, width: rect.width, height: rect.height }}
      />
      <Popover
        open
        modal={false}
        onOpenChange={(open) => {
          if (!open) {
            onClose();
          }
        }}
      >
        <PopoverContent anchor={anchor} side="bottom" sideOffset={10} className="w-80" data-slot="coachmark">
          <div className="flex items-start justify-between gap-2">
            <PopoverHeader>
              <span className="text-xs text-muted-foreground">{labels.progress(step, total)}</span>
              <PopoverTitle>{title}</PopoverTitle>
            </PopoverHeader>
            <Button
              variant="ghost"
              size="icon-xs"
              aria-label={labels.close}
              onClick={onClose}
              className="-mt-1 -mr-1"
            >
              <XIcon />
            </Button>
          </div>
          <PopoverDescription render={<div />}>{children}</PopoverDescription>
          <div className="flex justify-end gap-2">
            {onBack && step > 1 ? (
              <Button variant="ghost" size="sm" onClick={onBack}>
                {labels.back}
              </Button>
            ) : null}
            <Button size="sm" onClick={onNext}>
              {last ? labels.done : labels.next}
            </Button>
          </div>
        </PopoverContent>
      </Popover>
    </>
  );
}
