// As ferramentas do editor de PDF: o que cada uma cria quando a pessoa clica ou arrasta na página.
import {
  MIN_SIDE,
  PDF_EDIT_COLORS,
  rectBetween,
  type PdfEdit,
  type PdfPageSize,
  type PdfPoint,
  type PdfRect,
} from "@foundation/ui/lib/pdf-edit";
import { textAt, type PdfTextRun } from "@foundation/ui/lib/pdf-edit-text";

export type PdfEditTool = "select" | PdfEdit["kind"];

/** O que fazer com a ferramenta escolhida. */
export const PDF_TOOL_HINTS: Record<PdfEditTool, string> = {
  select: "Clique numa edição para ajustar; arraste para mover.",
  note: "Clique onde a nota começa.",
  replace: "Clique na medida ou no texto do desenho. Em desenho escaneado, arraste em volta dele.",
  erase: "Clique num texto ou arraste em volta do que deve sair do desenho.",
  roughness: "Clique na superfície que leva o símbolo.",
  critical: "Clique na medida que não admite desvio, ou arraste em volta dela.",
  arrow: "Comece pelo ponto que quer mostrar e solte onde cabe o texto.",
  frame: "Arraste em volta do que quer destacar.",
};

const COLOR = PDF_EDIT_COLORS[0].value;
/** O texto trocado entra no lugar do antigo: preto, como o resto do desenho. */
const INK = PDF_EDIT_COLORS[3].value;

/** A letra das notas acompanha a folha: 10 pt numa A4 fica ilegível numa A1. */
export const noteSize = ({ width, height }: PdfPageSize) =>
  Math.min(36, Math.max(9, Math.round(Math.min(width, height) / 60)));

const around = (point: PdfPoint, width: number, height: number, page: PdfPageSize) =>
  rectBetween(
    { x: point.x - width / 2, y: point.y - height / 2 },
    { x: point.x + width / 2, y: point.y + height / 2 },
    page,
  );

const grown = ({ x, y, width, height }: PdfRect, by: number, page: PdfPageSize) =>
  rectBetween({ x: x - by, y: y - by }, { x: x + width + by, y: y + height + by }, page);

type Gesture = {
  tool: PdfEditTool;
  id: string;
  page: number;
  size: PdfPageSize;
  from: PdfPoint;
  to: PdfPoint;
  /** O texto que a página já tem. */
  runs: readonly PdfTextRun[];
};

/** O que o gesto cria, ou `null` quando a ferramenta não cria nada ali. */
export function createdEdit({ tool, id, page, size, from, to, runs }: Gesture): PdfEdit | null {
  const base = { id, page };
  const dragged = rectBetween(from, to, size);
  const isDrag = dragged.width >= MIN_SIDE && dragged.height >= MIN_SIDE;
  const letter = noteSize(size);
  const run = isDrag ? null : textAt(runs, from);

  switch (tool) {
    case "select":
      return null;
    case "note":
      return { ...base, kind: "note", ...from, text: "", size: letter, color: COLOR, angle: 0, boxed: true };
    case "roughness":
      return {
        ...base,
        kind: "roughness",
        ...from,
        text: "Ra 1,6",
        process: "machined",
        size: letter,
        color: COLOR,
      };
    case "arrow": {
      const drawn = Math.hypot(to.x - from.x, to.y - from.y) >= MIN_SIDE;
      const tail = rectBetween(from, { x: from.x + letter * 5, y: from.y - letter * 4 }, size);
      return {
        ...base,
        kind: "arrow",
        // Quem arrasta começa pelo ponto que quer mostrar e solta onde o texto cabe.
        to: from,
        from: drawn ? to : { x: tail.x + tail.width, y: tail.y },
        text: "",
        size: letter,
        color: COLOR,
      };
    }
    case "replace": {
      if (run)
        return {
          ...base,
          kind: "replace",
          area: grown(run.area, 0.5, size),
          text: run.text,
          original: run.text,
          size: Math.round(run.size * 10) / 10,
          color: INK,
          angle: run.angle,
        };
      if (!isDrag) return null;
      const upright = dragged.height > dragged.width * 1.5;
      return {
        ...base,
        kind: "replace",
        area: dragged,
        text: "",
        size: Math.round(Math.min(letter * 2, Math.min(dragged.width, dragged.height) * 0.75) * 10) / 10,
        color: INK,
        angle: upright ? 270 : 0,
      };
    }
    case "erase":
      if (run) return { ...base, kind: "erase", area: grown(run.area, 0.5, size) };
      return isDrag ? { ...base, kind: "erase", area: dragged } : null;
    case "frame":
      if (run) return { ...base, kind: "frame", area: grown(run.area, 3, size), color: COLOR };
      return {
        ...base,
        kind: "frame",
        area: isDrag ? dragged : around(from, letter * 6, letter * 3, size),
        color: COLOR,
      };
    case "critical":
      return {
        ...base,
        kind: "critical",
        area: isDrag
          ? dragged
          : run
            ? grown(run.area, run.size * 0.35, size)
            : around(from, letter * 6, letter * 2.2, size),
        text: "Medida crítica",
        color: COLOR,
      };
  }
}
