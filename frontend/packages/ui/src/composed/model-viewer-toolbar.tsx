import {
  BoxIcon,
  CircleDotIcon,
  GhostIcon,
  Maximize2Icon,
  Minimize2Icon,
  ScanIcon,
  SplineIcon,
  SquareSplitVerticalIcon,
  type LucideIcon,
} from "lucide-react";
import { Button } from "@foundation/ui/components/button";
import { Hint } from "@foundation/ui/composed/hint";
import { SegmentedControl } from "@foundation/ui/composed/segmented-control";
import { modelViewLabels, type FileAxis, type ModelView } from "@foundation/ui/lib/model-view";
import type { Cut } from "@foundation/ui/composed/model-viewer-scene";

const views = (Object.keys(modelViewLabels) as ModelView[]).map((value) => ({
  value,
  label: modelViewLabels[value],
}));
const axes = (["x", "y", "z"] as FileAxis[]).map((value) => ({ value, label: value.toUpperCase() }));

export type ViewerLook = { edges: boolean; xray: boolean; cut: Cut | null };

type ToolbarProps = {
  view: ModelView;
  onView: (view: ModelView) => void;
  look: ViewerLook;
  onLook: (look: ViewerLook) => void;
  /** Quantos furos a peça tem (0 esconde o botão da lista). */
  holes: number;
  holesOpen: boolean;
  onHoles: () => void;
  /** Escolher só arestas (retas, círculos, arcos); `null` esconde o botão (modelo sem mapa). */
  edgesOnly: boolean | null;
  onEdgesOnly: () => void;
  expanded: boolean;
  onExpand: () => void;
  helpId: string;
};

/**
 * Os comandos embaixo da peça: as vistas prontas e, à direita, só ícones (com dica), do mais usado ao
 * menos. Ligar o corte abre uma segunda linha com o eixo e a posição do plano.
 */
export function ModelViewerToolbar(props: ToolbarProps) {
  const { view, onView, look, onLook, holes, holesOpen, onHoles, expanded, onExpand, helpId } = props;
  const { edgesOnly, onEdgesOnly } = props;
  const set = (patch: Partial<ViewerLook>) => onLook({ ...look, ...patch });
  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
        <SegmentedControl label="Vista da peça" value={view} onValueChange={onView} options={views} />
        <div className="ml-auto flex gap-0.5">
          {edgesOnly !== null ? (
            <Toggle
              icon={SplineIcon}
              label="Escolher só arestas (retas e círculos)"
              pressed={edgesOnly}
              onClick={onEdgesOnly}
            />
          ) : null}
          {holes > 0 ? (
            <Toggle icon={CircleDotIcon} label="Lista de furos" pressed={holesOpen} onClick={onHoles} />
          ) : null}
          <Toggle
            icon={SquareSplitVerticalIcon}
            label="Cortar a peça"
            pressed={look.cut !== null}
            onClick={() => set({ cut: look.cut ? null : { axis: "z", fraction: 0.5 } })}
          />
          <Toggle
            icon={GhostIcon}
            label="Peça transparente"
            pressed={look.xray}
            onClick={() => set({ xray: !look.xray })}
          />
          <Toggle
            icon={BoxIcon}
            label="Arestas"
            pressed={look.edges}
            onClick={() => set({ edges: !look.edges })}
          />
          <Hint label="Enquadrar a peça">
            <Button variant="ghost" size="icon-sm" aria-label="Enquadrar a peça" onClick={() => onView(view)}>
              <ScanIcon />
            </Button>
          </Hint>
          <Hint label={expanded ? "Sair da tela cheia" : "Tela cheia"}>
            <Button
              variant="ghost"
              size="icon-sm"
              aria-label={expanded ? "Sair da tela cheia" : "Tela cheia"}
              onClick={onExpand}
            >
              {expanded ? <Minimize2Icon /> : <Maximize2Icon />}
            </Button>
          </Hint>
        </div>
      </div>
      {look.cut ? (
        <div className="flex items-center gap-3">
          <SegmentedControl
            label="Eixo do corte"
            value={look.cut.axis}
            onValueChange={(axis) => set({ cut: { axis, fraction: look.cut!.fraction } })}
            options={axes}
          />
          <input
            type="range"
            min={0}
            max={1}
            step={0.005}
            value={look.cut.fraction}
            aria-label="Posição do corte"
            onChange={(event) => set({ cut: { axis: look.cut!.axis, fraction: Number(event.target.value) } })}
            className="min-w-0 flex-1 accent-primary"
          />
        </div>
      ) : null}
      <p id={helpId} className="sr-only">
        Arraste para girar, role para aproximar e arraste com o botão direito ou com dois dedos para mover.
        Clique numa face, aresta ou furo para ver a medida (com "Escolher só arestas", o clique pega a reta ou
        o círculo mais perto); Shift e clique noutro elemento para medir entre os dois; Esc limpa.
      </p>
    </div>
  );
}

type ToggleProps = { icon: LucideIcon; label: string; pressed: boolean; onClick: () => void };

function Toggle({ icon: Icon, label, pressed, onClick }: ToggleProps) {
  return (
    <Hint label={label}>
      <Button
        variant={pressed ? "secondary" : "ghost"}
        size="icon-sm"
        aria-label={label}
        aria-pressed={pressed}
        onClick={onClick}
      >
        <Icon />
      </Button>
    </Hint>
  );
}
