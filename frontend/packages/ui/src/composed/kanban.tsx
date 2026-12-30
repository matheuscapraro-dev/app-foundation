// Quadro kanban: colunas, cartões que se arrastam entre elas e zonas de ação (ex.: "ganho",
// "perdido") que aparecem durante o arrasto. Aqui mora só a mecânica; o que é um cartão e o que
// acontece quando ele muda de coluna é de quem usa.
//
// Arrastar funciona com mouse, toque (segurando o dedo) e teclado (espaço pega e solta, setas
// escolhem a coluna). Quem usa precisa oferecer também um caminho sem arrasto (um menu "Mover
// para..."): é mais confortável no celular e é o que leitores de tela esperam.
import {
  DndContext,
  DragOverlay,
  KeyboardCode,
  KeyboardSensor,
  MouseSensor,
  TouchSensor,
  useDraggable,
  useDroppable,
  useSensor,
  useSensors,
  type Announcements,
  type DragEndEvent,
  type DragStartEvent,
  type UniqueIdentifier,
} from "@dnd-kit/core";
import {
  createContext,
  use,
  useState,
  type ComponentProps,
  type ReactNode,
  type SyntheticEvent,
} from "react";
import { Skeleton } from "@foundation/ui/components/skeleton";
import {
  collisionDetection,
  COLUMN_PREFIX,
  DRAG_INSTRUCTIONS,
  keyboardCoordinates,
  parseTarget,
  ZONE_PREFIX,
} from "@foundation/ui/lib/kanban-dnd";
import { cn } from "@foundation/ui/lib/utils";

type KanbanState = {
  /** O cartão sendo arrastado agora, se houver. */
  activeId: string | null;
  /** A coluna de onde ele saiu. */
  activeColumnId: string | null;
};

const KanbanContext = createContext<KanbanState>({ activeId: null, activeColumnId: null });

export type KanbanMove = { itemId: string; fromColumnId: string; toColumnId: string };
export type KanbanZoneDrop = { itemId: string; fromColumnId: string; zoneId: string };

type KanbanBoardProps = Omit<ComponentProps<"div">, "children"> & {
  /** As colunas (`KanbanColumn`). */
  children: ReactNode;
  /** As zonas de ação (`KanbanDropZones`), se houver. */
  zones?: ReactNode;
  /** O cartão foi solto em outra coluna. */
  onMove: (move: KanbanMove) => void;
  /** O cartão foi solto numa zona de ação. */
  onDropInZone?: (drop: KanbanZoneDrop) => void;
  /** O cartão que acompanha o ponteiro enquanto é arrastado. */
  renderOverlay: (itemId: string) => ReactNode;
  /** Nomes que o leitor de tela anuncia durante o arrasto. */
  labels: {
    item: (itemId: string) => string;
    column: (columnId: string) => string;
    zone?: (zoneId: string) => string;
  };
};

export function KanbanBoard({
  children,
  zones,
  onMove,
  onDropInZone,
  renderOverlay,
  labels,
  className,
  ...props
}: KanbanBoardProps) {
  const [active, setActive] = useState<{ id: string; columnId: string } | null>(null);

  const sensors = useSensors(
    // Só arrasta depois de o mouse andar um pouco: um clique simples continua sendo um clique.
    useSensor(MouseSensor, { activationConstraint: { distance: 6 } }),
    // No toque, segurar o dedo pega o cartão; deslizar rápido continua rolando a tela.
    useSensor(TouchSensor, { activationConstraint: { delay: 220, tolerance: 6 } }),
    useSensor(KeyboardSensor, {
      coordinateGetter: keyboardCoordinates,
      // Enter fica livre para abrir o cartão; quem pega e solta é o espaço.
      keyboardCodes: {
        start: [KeyboardCode.Space],
        cancel: [KeyboardCode.Esc],
        end: [KeyboardCode.Space, KeyboardCode.Enter],
      },
    }),
  );

  const targetLabel = (droppableId: UniqueIdentifier): string => {
    const target = parseTarget(droppableId);
    return target.kind === "zone" ? (labels.zone?.(target.id) ?? target.id) : labels.column(target.id);
  };

  const announcements: Announcements = {
    onDragStart: ({ active: dragged }) => `Movendo ${labels.item(String(dragged.id))}.`,
    onDragOver: ({ active: dragged, over }) =>
      over ? `${labels.item(String(dragged.id))}: sobre ${targetLabel(over.id)}.` : undefined,
    onDragEnd: ({ active: dragged, over }) =>
      over
        ? `${labels.item(String(dragged.id))}: solto em ${targetLabel(over.id)}.`
        : `${labels.item(String(dragged.id))}: solto de volta no lugar.`,
    onDragCancel: ({ active: dragged }) =>
      `Movimento cancelado. ${labels.item(String(dragged.id))} não mudou.`,
  };

  const handleDragStart = ({ active: dragged }: DragStartEvent) => {
    setActive({ id: String(dragged.id), columnId: String(dragged.data.current?.columnId ?? "") });
  };

  const handleDragEnd = ({ active: dragged, over }: DragEndEvent) => {
    setActive(null);
    if (!over) {
      return;
    }

    const itemId = String(dragged.id);
    const fromColumnId = String(dragged.data.current?.columnId ?? "");
    const target = parseTarget(over.id);

    if (target.kind === "zone") {
      onDropInZone?.({ itemId, fromColumnId, zoneId: target.id });
    } else if (target.id !== fromColumnId) {
      onMove({ itemId, fromColumnId, toColumnId: target.id });
    }
  };

  // Ao soltar, a cópia que acompanhava o ponteiro some na hora: quem leva o cartão até a coluna nova
  // é a transição da lista (View Transitions). Só sem a API a cópia volta voando ao lugar de origem.
  const reducedMotion =
    typeof window !== "undefined" && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  const dropAnimation =
    reducedMotion || (typeof document !== "undefined" && "startViewTransition" in document)
      ? null
      : undefined;

  return (
    <KanbanContext value={{ activeId: active?.id ?? null, activeColumnId: active?.columnId ?? null }}>
      <DndContext
        sensors={sensors}
        collisionDetection={collisionDetection}
        onDragStart={handleDragStart}
        onDragEnd={handleDragEnd}
        onDragCancel={() => setActive(null)}
        accessibility={{ announcements, screenReaderInstructions: { draggable: DRAG_INSTRUCTIONS } }}
      >
        <div
          data-slot="kanban-board"
          className={cn(
            // No celular cada coluna "encaixa" ao deslizar; no monitor a rolagem é livre. A rolagem
            // de lado fica contida no quadro: chegar na ponta não vira "voltar" do navegador.
            "flex min-h-0 flex-1 snap-x snap-mandatory gap-3 overflow-x-auto overscroll-x-contain pb-2 sm:snap-none",
            className,
          )}
          {...props}
        >
          {children}
        </div>
        {zones}
        <DragOverlay dropAnimation={dropAnimation}>{active ? renderOverlay(active.id) : null}</DragOverlay>
      </DndContext>
    </KanbanContext>
  );
}

// A forma de uma coluna, igual na coluna de verdade e no esqueleto. Celular: uma coluna quase
// inteira por vez. Monitor: as colunas dividem a largura (até um máximo confortável de leitura) e
// só rolam de lado quando não cabem.
const COLUMN_SHAPE =
  "flex max-h-full w-[85%] shrink-0 snap-center flex-col rounded-xl bg-kanban-column sm:w-auto sm:max-w-sm sm:min-w-64 sm:flex-1";

/** Uma coluna do quadro: `KanbanColumnHeader` seguido de `KanbanColumnBody`. */
export function KanbanColumn({ id, className, ...props }: ComponentProps<"section"> & { id: string }) {
  const { setNodeRef, isOver } = useDroppable({ id: `${COLUMN_PREFIX}${id}` });
  const { activeColumnId } = use(KanbanContext);

  return (
    <section
      ref={setNodeRef}
      data-slot="kanban-column"
      // Por onde `KanbanColumnTabs` acha a coluna para rolar até ela e saber qual está à vista.
      data-column-id={id}
      // Só destaca a coluna de destino; soltar na de origem não muda nada.
      data-over={isOver && activeColumnId !== id ? "" : undefined}
      className={cn(
        COLUMN_SHAPE,
        "ring-1 ring-transparent transition-shadow ring-inset data-over:bg-primary/5 data-over:ring-primary/40",
        className,
      )}
      {...props}
    />
  );
}

/** O topo fixo de uma coluna: o nome da etapa, os totais e os atalhos. */
export function KanbanColumnHeader({ className, ...props }: ComponentProps<"header">) {
  return (
    <header
      data-slot="kanban-column-header"
      className={cn("flex items-center gap-2 px-3.5 pt-3.5 pb-2.5", className)}
      {...props}
    />
  );
}

/** A lista de cartões de uma coluna. Rola por dentro quando os cartões não cabem. */
export function KanbanColumnBody({ className, ...props }: ComponentProps<"div">) {
  return (
    <div
      data-slot="kanban-column-body"
      className={cn("flex min-h-24 flex-1 flex-col gap-2 overflow-y-auto p-2 pt-0", className)}
      {...props}
    />
  );
}

type KanbanCardProps = ComponentProps<"div"> & {
  id: string;
  /** A coluna em que o cartão está. */
  columnId: string;
  /** Nome do cartão para leitores de tela (ex.: o título do negócio). */
  label: string;
  /** Cartão que não pode ser arrastado (sem permissão, por exemplo). */
  locked?: boolean;
};

/**
 * Um cartão arrastável. O cartão inteiro responde ao arrasto; botões e menus dentro dele devem
 * ficar em `KanbanCardControls`, para um clique neles não começar um arrasto.
 */
export function KanbanCard({ id, columnId, label, locked = false, className, ...props }: KanbanCardProps) {
  const { attributes, listeners, setNodeRef, isDragging } = useDraggable({
    id,
    data: { columnId },
    disabled: locked,
    // "group" e não "button": um botão esconderia dos leitores de tela os controles de dentro.
    attributes: { role: "group", roleDescription: "cartão arrastável" },
  });

  // Travado, o cartão é só um grupo: sem foco, sem "arrastável" e, principalmente, sem
  // aria-disabled, que desativaria também os botões de dentro para leitores de tela.
  const dragProps = locked ? { role: "group" } : { ...attributes, ...listeners };

  return (
    <div
      ref={setNodeRef}
      data-slot="kanban-card"
      data-dragging={isDragging ? "" : undefined}
      aria-label={label}
      className={cn(
        "relative touch-manipulation rounded-lg outline-none select-none focus-visible:ring-3 focus-visible:ring-ring/50 data-dragging:opacity-40",
        !locked && "cursor-grab",
        className,
      )}
      {...dragProps}
      {...props}
    />
  );
}

/**
 * Onde ficam os botões e menus de um cartão. Segura os eventos que começariam um arrasto,
 * inclusive os que vêm de um menu aberto (que, para o React, continua sendo filho do cartão).
 */
export function KanbanCardControls({ className, ...props }: ComponentProps<"div">) {
  const stop = (event: SyntheticEvent) => event.stopPropagation();

  return (
    <div
      role="presentation"
      data-slot="kanban-card-controls"
      className={cn("relative z-10", className)}
      onMouseDown={stop}
      onTouchStart={stop}
      onKeyDown={stop}
      {...props}
    />
  );
}

/** A faixa de zonas de ação. Só existe enquanto um cartão está sendo arrastado. */
export function KanbanDropZones({ className, ...props }: ComponentProps<"div">) {
  const { activeId } = use(KanbanContext);

  if (activeId === null) {
    return null;
  }

  return (
    <div
      data-slot="kanban-drop-zones"
      className={cn(
        // Sobe de baixo ao aparecer (`starting:` é o estado do primeiro quadro).
        "pointer-events-none fixed inset-x-0 bottom-4 z-40 flex justify-center gap-3 px-4 transition-[opacity,translate] duration-(--duration-normal) starting:translate-y-4 starting:opacity-0",
        className,
      )}
      {...props}
    />
  );
}

/** Uma zona de ação: soltar o cartão aqui dispara `onDropInZone` do quadro. */
export function KanbanDropZone({ id, className, ...props }: ComponentProps<"div"> & { id: string }) {
  const { setNodeRef, isOver } = useDroppable({ id: `${ZONE_PREFIX}${id}` });

  return (
    <div
      ref={setNodeRef}
      data-slot="kanban-drop-zone"
      data-over={isOver ? "" : undefined}
      className={cn(
        "pointer-events-auto flex h-14 min-w-36 items-center justify-center gap-2 rounded-xl border-2 border-dashed bg-background/95 px-5 text-sm font-medium shadow-lg backdrop-blur transition-transform data-over:scale-105",
        className,
      )}
      {...props}
    />
  );
}

type KanbanSkeletonProps = {
  /** O que está carregando, para leitores de tela (ex.: "Carregando o funil"). */
  label: string;
  /** Quantos cartões de mentira em cada coluna. */
  columns?: readonly number[];
};

/** O quadro enquanto carrega pela primeira vez: mesmas colunas, cartões de mentira. */
export function KanbanSkeleton({ label, columns = [3, 2, 1, 2] }: KanbanSkeletonProps) {
  return (
    <div
      data-slot="kanban-skeleton"
      className="flex min-h-0 flex-1 gap-3 overflow-hidden"
      aria-busy="true"
      aria-label={label}
    >
      {columns.map((cards, column) => (
        <div key={column} className={cn(COLUMN_SHAPE, "gap-2 p-3")}>
          <Skeleton className="h-5 w-28" />
          <Skeleton className="mb-1 h-3 w-16" />
          {Array.from({ length: cards }, (_, card) => (
            <Skeleton key={card} className="h-20 rounded-lg" />
          ))}
        </div>
      ))}
    </div>
  );
}
