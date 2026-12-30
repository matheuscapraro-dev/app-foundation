// Os dados que o Gantt desenha. O componente não sabe o que é um pedido ou uma peça: recebe linhas
// com barras (algo que dura de um dia a outro) e marcos (um ponto num dia), já na ordem de exibição.
// Datas são dias no formato "2026-11-18", e o fim de uma barra é inclusivo (o último dia dela).
import type { ReactNode } from "react";
import type { PaletteColorName } from "@foundation/ui/lib/palette";

export type GanttZoom = "day" | "week" | "month";
export type GanttDensity = "comfortable" | "compact";

/** Como a barra está: muda a forma e o ícone, não só a cor. */
export type GanttBarState = "planned" | "active" | "done" | "late" | "unassigned";

export type GanttSpan = { start: string; end: string };

export type GanttBar = GanttSpan & {
  id: string;
  /** Texto curto dentro da barra quando cabe ("Usinagem · Tornopar"). */
  label?: string;
  /** O essencial do texto, para a barra estreita onde o `label` não cabe ("Usinagem"). */
  shortLabel?: string;
  /** Frase completa para leitor de tela e dica ("Usinagem CNC, Tornopar, 18 a 25/11, 6 dias úteis"). */
  description: string;
  color: PaletteColorName;
  state?: GanttBarState;
  /** Data fixada: desenha o alfinete. */
  pinned?: boolean;
  /** O plano aceito, desenhado como um traço sob a barra. */
  baseline?: GanttSpan;
  /** "all": não se move nem estica; "start": só o fim pode mudar (já começou). */
  locked?: "all" | "start";
  /** Conteúdo da dica ao passar o mouse; sem ele, a dica mostra `description`. */
  tooltip?: ReactNode;
};

export type GanttMilestoneState = "pending" | "done" | "overdue";

export type GanttMilestone = {
  id: string;
  date: string;
  label: string;
  state?: GanttMilestoneState;
};

export type GanttSummaryTone = "ok" | "risk" | "late";

export type GanttRow = {
  id: string;
  /** O que aparece na coluna da esquerda. */
  label: ReactNode;
  /** O mesmo, em texto, para leitor de tela. */
  textLabel: string;
  /** Selo ao lado do nome ("passa 3 d"). */
  badge?: ReactNode;
  /** 0 = grupo; 1 = item dentro do grupo; 2 = detalhe. */
  depth?: number;
  hasChildren?: boolean;
  expanded?: boolean;
  bars?: GanttBar[];
  milestones?: GanttMilestone[];
  /** Barra fina de resumo (grupo recolhido), com um texto curto depois dela ("até 3 dez"). */
  summary?: GanttSpan & { tone: GanttSummaryTone; label?: string };
  /** O dia prometido: um tique vermelho no fim desse dia. */
  deadline?: string;
};

export type GanttEditKind = "move" | "resize-start" | "resize-end";

/** O que a pessoa está propondo: as datas novas da barra que ela pegou. */
export type GanttEditRequest = GanttSpan & {
  kind: GanttEditKind;
  barId: string;
  /** Todas as barras que se movem juntas (a pegada e as selecionadas). */
  barIds: string[];
};

export type GanttPreviewTone = "ok" | "warning" | "danger";

/** A resposta do app para uma proposta: onde tudo fica e o que isso significa. */
export type GanttPreview = {
  bars: Record<string, GanttSpan>;
  milestones?: Record<string, string>;
  /** "Entrega 24/11 → 28/11 · passa 1 dia útil". Também é anunciado ao leitor de tela. */
  message: string;
  tone: GanttPreviewTone;
  /** Motivo para não deixar soltar ("Já concluída"). */
  blocked?: string;
};

export type GanttConfirmProps = {
  request: GanttEditRequest;
  preview: GanttPreview;
  confirm: () => void;
  cancel: () => void;
};
