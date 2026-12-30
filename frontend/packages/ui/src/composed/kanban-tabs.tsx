// As abas de coluna do quadro no celular: uma por coluna, com o total, para pular direto a uma
// etapa em vez de deslizar por todas. Acompanham o quadro: a coluna mais à vista é a marcada.
import { useEffect, useRef, useState, type ReactNode, type RefObject } from "react";
import { cn } from "@foundation/ui/lib/utils";

export type KanbanTab = {
  /** O mesmo `id` da `KanbanColumn`. */
  id: string;
  label: string;
  /** Um número ao lado do nome (ex.: quantos cartões a coluna tem). */
  count?: ReactNode;
};

type KanbanColumnTabsProps = {
  /** O elemento do `KanbanBoard`: passe o mesmo `ref` para os dois. */
  boardRef: RefObject<HTMLElement | null>;
  tabs: readonly KanbanTab[];
  /** Nome do grupo para leitores de tela (ex.: "Etapas do funil"). */
  label: string;
  className?: string;
};

const columnsOf = (board: HTMLElement) =>
  Array.from(board.querySelectorAll<HTMLElement>("[data-slot=kanban-column]"));

const reducedMotion = () =>
  typeof window !== "undefined" && window.matchMedia("(prefers-reduced-motion: reduce)").matches;

export function KanbanColumnTabs({ boardRef, tabs, label, className }: KanbanColumnTabsProps) {
  const [activeId, setActiveId] = useState<string | null>(tabs[0]?.id ?? null);
  const stripRef = useRef<HTMLDivElement>(null);

  // A coluna que mais aparece dentro do quadro é a aba marcada (segue o dedo ao deslizar).
  useEffect(() => {
    const board = boardRef.current;
    if (!board || typeof IntersectionObserver === "undefined") {
      return;
    }

    const visible = new Map<string, number>();
    const observer = new IntersectionObserver(
      (entries) => {
        for (const entry of entries) {
          const id = (entry.target as HTMLElement).dataset.columnId;
          if (id) {
            visible.set(id, entry.intersectionRatio);
          }
        }
        let best: string | null = null;
        let bestRatio = 0;
        for (const [id, ratio] of visible) {
          if (ratio > bestRatio) {
            best = id;
            bestRatio = ratio;
          }
        }
        if (best) {
          setActiveId(best);
        }
      },
      { root: board, threshold: [0.25, 0.5, 0.75, 1] },
    );
    for (const column of columnsOf(board)) {
      observer.observe(column);
    }
    return () => observer.disconnect();
  }, [boardRef, tabs]);

  // A aba marcada fica à vista na própria faixa, quando há mais abas do que cabem.
  useEffect(() => {
    const strip = stripRef.current;
    const tab = strip
      ? Array.from(strip.children).find((child) => (child as HTMLElement).dataset.tabId === activeId)
      : undefined;
    if (!strip || !(tab instanceof HTMLElement)) {
      return;
    }
    const left = tab.offsetLeft - (strip.clientWidth - tab.offsetWidth) / 2;
    strip.scrollTo({ left: Math.max(0, left), behavior: reducedMotion() ? "auto" : "smooth" });
  }, [activeId]);

  const goTo = (id: string) => {
    setActiveId(id);
    const board = boardRef.current;
    const column = board ? columnsOf(board).find((element) => element.dataset.columnId === id) : undefined;
    column?.scrollIntoView({
      behavior: reducedMotion() ? "auto" : "smooth",
      inline: "center",
      block: "nearest",
    });
  };

  return (
    <nav aria-label={label} data-slot="kanban-tabs" className="min-w-0">
      {/* `className` vai na faixa que rola: com margens negativas, ela corre de borda a borda. */}
      <div ref={stripRef} className={cn("no-scrollbar flex gap-1.5 overflow-x-auto", className)}>
        {tabs.map((tab) => {
          const active = tab.id === activeId;
          return (
            <button
              key={tab.id}
              type="button"
              data-tab-id={tab.id}
              aria-current={active ? "true" : undefined}
              onClick={() => goTo(tab.id)}
              className={cn(
                "inline-flex h-8 shrink-0 items-center gap-1.5 rounded-full border px-3 text-xs font-medium whitespace-nowrap transition-colors outline-none select-none focus-visible:ring-3 focus-visible:ring-ring/50",
                active
                  ? "border-primary bg-primary text-primary-foreground"
                  : "bg-background text-muted-foreground hover:bg-muted hover:text-foreground",
              )}
            >
              {tab.label}
              {tab.count !== undefined ? (
                <span className={cn("tabular-nums", active ? "opacity-80" : "opacity-70")}>{tab.count}</span>
              ) : null}
            </button>
          );
        })}
      </div>
    </nav>
  );
}
