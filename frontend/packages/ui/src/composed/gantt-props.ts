// As propriedades do Gantt (em arquivo próprio para o componente caber no limite de tamanho).
import type { ReactNode } from "react";
import type {
  GanttConfirmProps,
  GanttDensity,
  GanttEditRequest,
  GanttPreview,
  GanttRow,
  GanttZoom,
} from "@foundation/ui/lib/gantt-types";

export type GanttProps = {
  rows: GanttRow[];
  /** O intervalo desenhado, inclusivo ("2026-11-01" a "2027-01-31"). */
  from: string;
  to: string;
  today: string;
  zoom: GanttZoom;
  onZoomChange?: (zoom: GanttZoom) => void;
  isWorkday?: (iso: string) => boolean;
  compressNonWorkdays?: boolean;
  density?: GanttDensity;
  /** Nome acessível do Gantt ("Plano do pedido PED-0042"). */
  label: string;
  /** Título da coluna da esquerda. */
  corner?: ReactNode;
  /** Onde a largura da coluna da esquerda fica guardada. */
  columnStorageKey?: string;
  selectedBarIds?: string[];
  onSelectionChange?: (ids: string[]) => void;
  onBarActivate?: (barId: string) => void;
  onToggleRow?: (rowId: string) => void;
  onPreview?: (request: GanttEditRequest) => GanttPreview | null;
  onCommit?: (request: GanttEditRequest, preview: GanttPreview) => void;
  /** O cartão de confirmar depois de soltar; sem ele, soltar grava direto. */
  renderConfirm?: (props: GanttConfirmProps) => ReactNode;
  /** Mostrar os marcos (numa faixa embaixo das barras). Desligado, a tela fica só com as etapas. */
  showMilestones?: boolean;
  /** Mostrar o traço do plano aceito embaixo de cada barra. */
  showBaseline?: boolean;
  /** Uma data que vale para todas as linhas ("Prometido 08/12"): linha de cima a baixo, com o nome no cabeçalho. */
  deadline?: { date: string; label: string };
  /** No zoom de dia, os dias estreitam (até o mínimo legível) para o intervalo inteiro caber na largura. */
  fitRange?: boolean;
  /** Altura máxima: com menos linhas, o Gantt encolhe até o conteúdo (sem faixa vazia embaixo). */
  maxHeight?: number;
  /** Ao mudar, rola até esta barra e a põe no foco do teclado (busca, link direto); selecionar é do app. */
  revealBarId?: string | null;
  loading?: boolean;
  empty?: ReactNode;
  className?: string;
};
