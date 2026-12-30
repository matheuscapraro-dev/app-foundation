// As edições de um PDF (notas, trocas de texto, marcas) como dados: o que a pessoa pôs, onde, em qual página. A tela
// desenha e o arquivo novo é gravado a partir da mesma lista de traços (`marksOf`), então o que se vê é o que sai.
//
// Tudo em pontos da página como ela aparece (já com o giro do próprio PDF), a partir do canto de cima à esquerda.

export type PdfPoint = { x: number; y: number };
export type PdfRect = { x: number; y: number; width: number; height: number };
/** O giro do texto, no sentido do relógio: a cota em pé de um desenho técnico é 270. */
export type PdfAngle = 0 | 90 | 180 | 270;
export type PdfPageSize = { width: number; height: number };

type Base = { id: string; page: number };
/** Um texto escrito: com os desvios de cima e de baixo, sai como cota com tolerância (`20 +0,02 / 0`). */
type Writing = { text: string; upper?: string; lower?: string; size: number; color: string; angle: PdfAngle };

export type PdfNoteEdit = Base & Writing & { kind: "note"; x: number; y: number; boxed: boolean };
/** Um texto do PDF trocado por outro: o que estava na área sai do arquivo, não fica por baixo. */
export type PdfReplaceEdit = Base & Writing & { kind: "replace"; area: PdfRect; original?: string };
export type PdfEraseEdit = Base & { kind: "erase"; area: PdfRect };
export type PdfFrameEdit = Base & { kind: "frame"; area: PdfRect; color: string };
/** A medida que não admite desvio: o contorno arredondado de cota de inspeção (ISO 129-1), com o aviso embaixo. */
export type PdfCriticalEdit = Base & { kind: "critical"; area: PdfRect; text: string; color: string };
/** Aponta para `to`; o texto fica no começo da seta. */
export type PdfArrowEdit = Base & {
  kind: "arrow";
  from: PdfPoint;
  to: PdfPoint;
  text: string;
  size: number;
  color: string;
};
/** O símbolo de rugosidade (ISO 21920-1): livre, com remoção de material ou sem. */
export type PdfRoughnessProcess = "any" | "machined" | "unmachined";
export type PdfRoughnessEdit = Base & {
  kind: "roughness";
  x: number;
  y: number;
  text: string;
  process: PdfRoughnessProcess;
  size: number;
  color: string;
};

export type PdfEdit =
  | PdfNoteEdit
  | PdfReplaceEdit
  | PdfEraseEdit
  | PdfFrameEdit
  | PdfCriticalEdit
  | PdfArrowEdit
  | PdfRoughnessEdit;

/** O que se desenha: um traço (caminho SVG) ou uma linha de texto pela base da letra. */
export type PdfMark =
  | { type: "path"; d: string; stroke?: string; fill?: string; width?: number }
  | { type: "text"; x: number; y: number; text: string; size: number; color: string; angle: PdfAngle };

/** A largura de um texto na fonte do editor, em pontos. */
export type MeasureText = (text: string, size: number) => number;

export const PDF_EDIT_COLORS = [
  { value: "#c2410c", label: "Laranja" },
  { value: "#b91c1c", label: "Vermelho" },
  { value: "#1d4ed8", label: "Azul" },
  { value: "#111827", label: "Preto" },
] as const;

const LINE = 1.25;
const PADDING = 0.5;
const SMALL = 0.62;
/** O branco do papel: é o que fica no lugar do que foi apagado. */
export const PAPER = "#ffffff";

/** O que tira conteúdo do PDF: a página dessas edições é refeita como imagem. */
export const removesContent = (edit: PdfEdit): edit is PdfEraseEdit | PdfReplaceEdit =>
  edit.kind === "erase" || edit.kind === "replace";

const n = (value: number) => String(Math.round(value * 100) / 100);
const rectPath = ({ x, y, width, height }: PdfRect) =>
  `M${n(x)} ${n(y)} H${n(x + width)} V${n(y + height)} H${n(x)} Z`;

type Block = { width: number; height: number; marks: (origin: PdfPoint) => PdfMark[] };

/** Um ponto do bloco (sem giro, a partir do canto dele) no lugar em que ele aparece girado. */
function turned(point: PdfPoint, width: number, height: number, angle: PdfAngle): PdfPoint {
  if (angle === 90) return { x: height - point.y, y: point.x };
  if (angle === 180) return { x: width - point.x, y: height - point.y };
  if (angle === 270) return { x: point.y, y: width - point.x };
  return point;
}

/** O texto com as linhas e a tolerância já no lugar, e o tamanho que ele ocupa depois do giro. */
function writingBlock(writing: Writing, measure: MeasureText): Block {
  const { text, upper = "", lower = "", size, color, angle } = writing;
  const lines = text.split("\n");
  const last = lines.length - 1;
  const base = Math.max(...lines.map((line) => measure(line, size)));
  const deviations = [upper, lower].some((value) => value.trim() !== "");
  const small = size * SMALL;
  const after = measure(lines[last]!, size) + size * 0.2;
  const width = deviations
    ? Math.max(base, after + Math.max(measure(upper, small), measure(lower, small)))
    : base;
  const height = lines.length * size * LINE;
  const rows = lines.map((line, row) => ({ line, size, x: 0, y: size * (row * LINE + 0.98) }));
  if (deviations) {
    const bottom = size * (last * LINE + 0.98);
    rows.push({ line: upper, size: small, x: after, y: bottom - size * 0.42 });
    rows.push({ line: lower, size: small, x: after, y: bottom + size * 0.18 });
  }
  const sideways = angle === 90 || angle === 270;
  return {
    width: sideways ? height : width,
    height: sideways ? width : height,
    marks: (origin) =>
      rows
        .filter(({ line }) => line.trim() !== "")
        .map((row) => {
          const at = turned({ x: row.x, y: row.y }, width, height, angle);
          return {
            type: "text",
            x: origin.x + at.x,
            y: origin.y + at.y,
            text: row.line,
            size: row.size,
            color,
            angle,
          };
        }),
  };
}

const ROUGHNESS = { width: 1.5, height: 2.1 };

/** A área que a edição ocupa na página (para selecionar, arrastar e contornar). */
export function boundsOf(edit: PdfEdit, measure: MeasureText): PdfRect {
  if (edit.kind === "note") {
    const block = writingBlock(edit, measure);
    const pad = edit.boxed ? edit.size * PADDING * 2 : 0;
    return { x: edit.x, y: edit.y, width: block.width + pad, height: block.height + pad };
  }
  if (edit.kind === "arrow") {
    const x = Math.min(edit.from.x, edit.to.x);
    const y = Math.min(edit.from.y, edit.to.y);
    return {
      x,
      y,
      width: Math.abs(edit.from.x - edit.to.x),
      height: Math.abs(edit.from.y - edit.to.y),
    };
  }
  if (edit.kind === "roughness")
    return {
      x: edit.x,
      y: edit.y,
      width: edit.size * ROUGHNESS.width + measure(edit.text, edit.size),
      height: edit.size * ROUGHNESS.height,
    };
  return edit.area;
}

function arrowMarks(edit: PdfArrowEdit, measure: MeasureText): PdfMark[] {
  const { from, to, size, color } = edit;
  const length = Math.hypot(to.x - from.x, to.y - from.y) || 1;
  const [ux, uy] = [(to.x - from.x) / length, (to.y - from.y) / length];
  const head = Math.min(size * 0.9, length);
  const back = { x: to.x - ux * head, y: to.y - uy * head };
  const half = head * 0.3;
  const marks: PdfMark[] = [
    { type: "path", d: `M${n(from.x)} ${n(from.y)} L${n(back.x)} ${n(back.y)}`, stroke: color, width: 1 },
    {
      type: "path",
      d: `M${n(to.x)} ${n(to.y)} L${n(back.x - uy * half)} ${n(back.y + ux * half)} L${n(back.x + uy * half)} ${n(back.y - ux * half)} Z`,
      fill: color,
    },
  ];
  if (edit.text.trim() === "") return marks;
  // O texto fica do lado oposto da ponta, fora da linha.
  const block = writingBlock({ text: edit.text, size, color, angle: 0 }, measure);
  const gap = size * 0.35;
  const origin =
    Math.abs(ux) >= Math.abs(uy)
      ? { x: ux > 0 ? from.x - gap - block.width : from.x + gap, y: from.y - block.height / 2 }
      : { x: from.x - block.width / 2, y: uy > 0 ? from.y - gap - block.height : from.y + gap };
  return [...marks, ...block.marks(origin)];
}

function roughnessMarks(edit: PdfRoughnessEdit, measure: MeasureText): PdfMark[] {
  const { x, y, size: s, color } = edit;
  const tip = { x: x + s * 0.5, y: y + s * ROUGHNESS.height };
  const at = (dx: number, dy: number) => `${n(tip.x + dx * s)} ${n(tip.y - dy * s)}`;
  const right = 1 + measure(edit.text, s) / s;
  const stroke = { type: "path", stroke: color, width: Math.max(0.7, s * 0.08) } as const;
  const marks: PdfMark[] = [
    { ...stroke, d: `M${at(-0.5, 0.87)} L${at(0, 0)} L${at(1, 1.73)} L${at(right, 1.73)}` },
  ];
  if (edit.process === "machined") marks.push({ ...stroke, d: `M${at(-0.5, 0.87)} L${at(0.5, 0.87)}` });
  if (edit.process === "unmachined") {
    // Círculo encostado nos dois lados do V, em quatro curvas.
    const [r, k, cy] = [0.29, 0.16, 0.58];
    marks.push({
      ...stroke,
      d: `M${at(-r, cy)} C${at(-r, cy + k)} ${at(-k, cy + r)} ${at(0, cy + r)} C${at(k, cy + r)} ${at(r, cy + k)} ${at(r, cy)} C${at(r, cy - k)} ${at(k, cy - r)} ${at(0, cy - r)} C${at(-k, cy - r)} ${at(-r, cy - k)} ${at(-r, cy)} Z`,
    });
  }
  if (edit.text.trim() !== "")
    marks.push({
      type: "text",
      x: tip.x + s,
      y: tip.y - s * 0.72,
      text: edit.text,
      size: s,
      color,
      angle: 0,
    });
  return marks;
}

function criticalMarks(edit: PdfCriticalEdit, measure: MeasureText): PdfMark[] {
  const { x, y, width, height } = edit.area;
  const r = Math.min(width, height) / 2;
  const k = r * 0.4477;
  const [right, bottom] = [x + width, y + height];
  const p = (px: number, py: number) => `${n(px)} ${n(py)}`;
  const outline =
    `M${p(x + r, y)} L${p(right - r, y)} C${p(right - k, y)} ${p(right, y + k)} ${p(right, y + r)}` +
    ` L${p(right, bottom - r)} C${p(right, bottom - k)} ${p(right - k, bottom)} ${p(right - r, bottom)}` +
    ` L${p(x + r, bottom)} C${p(x + k, bottom)} ${p(x, bottom - k)} ${p(x, bottom - r)}` +
    ` L${p(x, y + r)} C${p(x, y + k)} ${p(x + k, y)} ${p(x + r, y)} Z`;
  const marks: PdfMark[] = [{ type: "path", d: outline, stroke: edit.color, width: 1.4 }];
  if (edit.text.trim() === "") return marks;
  const size = Math.min(9, Math.max(6, r));
  const block = writingBlock({ text: edit.text, size, color: edit.color, angle: 0 }, measure);
  return [...marks, ...block.marks({ x: x + width / 2 - block.width / 2, y: bottom + 1.5 })];
}

/** Os traços de uma edição, na ordem de desenhar. */
export function marksOf(edit: PdfEdit, measure: MeasureText): PdfMark[] {
  switch (edit.kind) {
    case "note": {
      const block = writingBlock(edit, measure);
      if (!edit.boxed) return block.marks(edit);
      const pad = edit.size * PADDING;
      return [
        { type: "path", d: rectPath(boundsOf(edit, measure)), fill: PAPER, stroke: edit.color, width: 0.8 },
        ...block.marks({ x: edit.x + pad, y: edit.y + pad }),
      ];
    }
    case "erase":
      return [{ type: "path", d: rectPath(edit.area), fill: PAPER }];
    case "replace": {
      const block = writingBlock(edit, measure);
      const { x, y, width, height } = edit.area;
      return [
        { type: "path", d: rectPath(edit.area), fill: PAPER },
        ...block.marks({ x: x + (width - block.width) / 2, y: y + (height - block.height) / 2 }),
      ];
    }
    case "frame":
      return [{ type: "path", d: rectPath(edit.area), stroke: edit.color, width: 1.4 }];
    case "critical":
      return criticalMarks(edit, measure);
    case "arrow":
      return arrowMarks(edit, measure);
    case "roughness":
      return roughnessMarks(edit, measure);
  }
}

/** O menor lado de uma área arrastada: menos que isso é um clique. */
export const MIN_SIDE = 4;

const clamp = (value: number, max: number) => Math.min(Math.max(0, value), Math.max(0, max));

export function rectBetween(a: PdfPoint, b: PdfPoint, page: PdfPageSize): PdfRect {
  const [x0, x1] = [clamp(Math.min(a.x, b.x), page.width), clamp(Math.max(a.x, b.x), page.width)];
  const [y0, y1] = [clamp(Math.min(a.y, b.y), page.height), clamp(Math.max(a.y, b.y), page.height)];
  return { x: x0, y: y0, width: x1 - x0, height: y1 - y0 };
}

/** A edição em outro lugar, sem sair da página. */
export function movedEdit<T extends PdfEdit>(
  edit: T,
  by: PdfPoint,
  page: PdfPageSize,
  measure: MeasureText,
): T {
  const box = boundsOf(edit, measure);
  const dx = clamp(box.x + by.x, page.width - box.width) - box.x;
  const dy = clamp(box.y + by.y, page.height - box.height) - box.y;
  const shift = (point: PdfPoint) => ({ x: point.x + dx, y: point.y + dy });
  if ("area" in edit) return { ...edit, area: { ...edit.area, ...shift(edit.area) } };
  if (edit.kind === "arrow") return { ...edit, from: shift(edit.from), to: shift(edit.to) };
  return { ...edit, ...shift(edit as PdfPoint) };
}

/** O canto de baixo à direita da área (ou a ponta da seta) puxado até o ponto. */
export function resizedEdit<T extends PdfEdit>(edit: T, to: PdfPoint, page: PdfPageSize): T {
  const point = { x: clamp(to.x, page.width), y: clamp(to.y, page.height) };
  if (edit.kind === "arrow") return { ...edit, to: point };
  if (!("area" in edit)) return edit;
  const { x, y } = edit.area;
  const [width, height] = [Math.max(MIN_SIDE, point.x - x), Math.max(MIN_SIDE, point.y - y)];
  return { ...edit, area: { x, y, width, height } };
}

const KIND_LABELS: Record<PdfEdit["kind"], string> = {
  note: "Nota",
  replace: "Texto trocado",
  erase: "Área apagada",
  frame: "Destaque",
  critical: "Medida crítica",
  arrow: "Seta",
  roughness: "Rugosidade",
};

/** Como a edição aparece na lista: o tipo e o começo do texto. */
export function labelOf(edit: PdfEdit): string {
  const text = "text" in edit ? edit.text.replace(/\s+/g, " ").trim() : "";
  const from = edit.kind === "replace" && edit.original ? `${edit.original} → ` : "";
  return text || from ? `${KIND_LABELS[edit.kind]}: ${from}${text}` : KIND_LABELS[edit.kind];
}
