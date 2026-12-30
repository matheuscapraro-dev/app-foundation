// A mecânica de arrastar do quadro kanban (`composed/kanban`): como os alvos são identificados,
// qual alvo vale quando o cartão é solto e como o teclado anda entre eles. Sem React aqui.
import {
  closestCorners,
  KeyboardCode,
  pointerWithin,
  type CollisionDetection,
  type KeyboardCoordinateGetter,
  type UniqueIdentifier,
} from "@dnd-kit/core";

export const COLUMN_PREFIX = "column:";
export const ZONE_PREFIX = "zone:";

export type DropTarget = { kind: "column" | "zone"; id: string };

export function parseTarget(droppableId: UniqueIdentifier): DropTarget {
  const id = String(droppableId);
  return id.startsWith(ZONE_PREFIX)
    ? { kind: "zone", id: id.slice(ZONE_PREFIX.length) }
    : { kind: "column", id: id.slice(COLUMN_PREFIX.length) };
}

// Com o ponteiro, vale o alvo que está debaixo dele. Com o teclado não há ponteiro: vale o alvo
// mais próximo de onde o cartão foi posto.
export const collisionDetection: CollisionDetection = (args) => {
  const underPointer = pointerWithin(args);
  return underPointer.length > 0 ? underPointer : closestCorners(args);
};

/** Com as setas, o cartão salta de coluna em coluna (ou desce para as zonas), em vez de andar aos poucos. */
export const keyboardCoordinates: KeyboardCoordinateGetter = (event, { context }) => {
  const { collisionRect, droppableContainers, droppableRects, over } = context;
  const step = event.code === KeyboardCode.Right ? 1 : event.code === KeyboardCode.Left ? -1 : 0;
  const vertical = event.code === KeyboardCode.Down || event.code === KeyboardCode.Up;

  if (!collisionRect || (step === 0 && !vertical)) {
    return undefined;
  }
  event.preventDefault();

  const targets = droppableContainers
    .getEnabled()
    .flatMap((container) => {
      const rect = droppableRects.get(container.id);
      return rect ? [{ id: String(container.id), rect }] : [];
    })
    .sort((a, b) => a.rect.left - b.rect.left);

  const overId = over ? String(over.id) : null;
  const inZone = overId?.startsWith(ZONE_PREFIX) ?? false;
  const columns = targets.filter((target) => target.id.startsWith(COLUMN_PREFIX));
  const zones = targets.filter((target) => target.id.startsWith(ZONE_PREFIX));

  let target: (typeof targets)[number] | undefined;
  if (step !== 0) {
    const row = inZone ? zones : columns;
    const index = row.findIndex((candidate) => candidate.id === overId);
    target = row[Math.min(Math.max(index + step, 0), row.length - 1)];
  } else {
    const goingDown = event.code === KeyboardCode.Down;
    const row = goingDown && !inZone ? zones : !goingDown && inZone ? columns : [];
    const center = collisionRect.left + collisionRect.width / 2;
    target = row.toSorted(
      (a, b) =>
        Math.abs(a.rect.left + a.rect.width / 2 - center) - Math.abs(b.rect.left + b.rect.width / 2 - center),
    )[0];
  }

  if (!target) {
    return undefined;
  }

  return {
    x: target.rect.left + (target.rect.width - collisionRect.width) / 2,
    y: target.rect.top + Math.max(0, Math.min(16, (target.rect.height - collisionRect.height) / 2)),
  };
};

export const DRAG_INSTRUCTIONS =
  "Para mover este cartão, pressione espaço. Use as setas para a esquerda e para a direita para " +
  "escolher a coluna, a seta para baixo para as ações, espaço para soltar e Esc para cancelar.";
