import { RulerIcon, XIcon } from "lucide-react";
import { Button } from "@foundation/ui/components/button";
import type { Readout } from "@foundation/ui/lib/model-measure";
import type { ScreenPoint } from "@foundation/ui/composed/model-viewer-scene";
import type { HoverTag } from "@foundation/ui/composed/model-viewer-selection";

type ReadoutCardProps = {
  readout: Readout | null;
  /** Esperando o segundo elemento da medida (botão "Medir até outro" ou toque). */
  awaiting: boolean;
  /** Já há dois elementos: o botão de medir some. */
  measuring: boolean;
  onMeasure: () => void;
  onClose: () => void;
};

/**
 * O cartão da consulta rápida: o que é o elemento clicado e a medida que importa. Num visualizador largo
 * fica no canto de cima; num estreito (painel lateral, celular), logo abaixo da peça, fora dela: por cima,
 * ele tapava a peça e o próximo clique não tinha onde cair. O lugar clicado fica marcado na peça.
 */
export function ReadoutCard({ readout, awaiting, measuring, onMeasure, onClose }: ReadoutCardProps) {
  if (!readout && !awaiting) return null;
  return (
    <div className="rounded-lg border bg-popover p-3 text-popover-foreground @md/viewer:absolute @md/viewer:top-2 @md/viewer:right-2 @md/viewer:z-10 @md/viewer:w-64 @md/viewer:shadow-md">
      {awaiting ? (
        <div className="flex items-start gap-2">
          <p className="flex-1 text-sm">
            <span className="pointer-coarse:hidden">Clique</span>
            <span className="hidden pointer-coarse:inline">Toque</span> em outra reta, círculo, face ou furo
            para medir até ele.
          </p>
          <CloseButton onClose={onClose} />
        </div>
      ) : readout ? (
        <>
          <div className="flex items-start gap-2">
            <p className="flex-1 text-xs text-muted-foreground">{readout.title}</p>
            <CloseButton onClose={onClose} />
          </div>
          <p className="text-lg leading-tight font-semibold tabular-nums">{readout.value}</p>
          {readout.details.map((detail) => (
            <p key={detail} className="text-xs text-muted-foreground tabular-nums">
              {detail}
            </p>
          ))}
          {readout.approximate ? (
            <p className="mt-1 text-xs text-muted-foreground">
              Aproximado: este modelo não traz as medidas exatas.
            </p>
          ) : null}
          {!measuring ? (
            <Button variant="ghost" size="sm" className="mt-1 -ml-2 h-7 px-2" onClick={onMeasure}>
              <RulerIcon />
              Medir até outro
            </Button>
          ) : null}
        </>
      ) : null}
    </div>
  );
}

function CloseButton({ onClose }: { onClose: () => void }) {
  return (
    <Button
      variant="ghost"
      size="icon-sm"
      className="-mt-1 -mr-1 size-6"
      aria-label="Fechar a medida"
      onClick={onClose}
    >
      <XIcon />
    </Button>
  );
}

type MeasureOverlayProps = {
  from: ScreenPoint | null;
  to: ScreenPoint | null;
  /** Um ponto só (canto ou ponto clicado), marcado sem linha. */
  point: ScreenPoint | null;
  /** A medida escrita na peça, como uma cota do desenho: no meio da linha ou ao lado do ponto. */
  label?: string;
};

/** A cota da medida entre dois elementos (linha e pontas) e o marcador de um ponto, por cima da peça. */
export function MeasureOverlay({ from, to, point, label }: MeasureOverlayProps) {
  const line = from?.visible && to?.visible ? { from, to } : null;
  const marker = point?.visible ? point : null;
  if (!line && !marker) return null;
  const anchor = line
    ? { x: (line.from.x + line.to.x) / 2, y: (line.from.y + line.to.y) / 2 }
    : { x: marker!.x, y: marker!.y - 14 };
  return (
    <>
      <svg className="pointer-events-none absolute inset-0 size-full text-primary" aria-hidden="true">
        {line ? (
          <>
            <line
              x1={line.from.x}
              y1={line.from.y}
              x2={line.to.x}
              y2={line.to.y}
              stroke="currentColor"
              strokeWidth={2}
              strokeDasharray="6 4"
            />
            <circle cx={line.from.x} cy={line.from.y} r={4} fill="currentColor" />
            <circle cx={line.to.x} cy={line.to.y} r={4} fill="currentColor" />
          </>
        ) : null}
        {marker ? (
          <circle
            cx={marker.x}
            cy={marker.y}
            r={5}
            fill="var(--background)"
            stroke="currentColor"
            strokeWidth={2.5}
          />
        ) : null}
      </svg>
      {label ? (
        <span
          className="pointer-events-none absolute -translate-x-1/2 -translate-y-full rounded-md bg-primary px-1.5 py-0.5 text-xs font-semibold whitespace-nowrap text-primary-foreground tabular-nums shadow-sm"
          style={{ left: anchor.x, top: anchor.y }}
          aria-hidden="true"
        >
          {label}
        </span>
      ) : null}
    </>
  );
}

/** A leitura do que está sob o mouse, ao lado do cursor: passar por cima já diz o Ø, o comprimento... */
export function HoverLabel({ hover }: { hover: HoverTag | null }) {
  if (!hover) return null;
  return (
    <span
      className="pointer-events-none absolute rounded-md border bg-popover/95 px-1.5 py-0.5 text-xs whitespace-nowrap text-popover-foreground tabular-nums shadow-sm"
      style={{ left: hover.x + 14, top: hover.y + 14 }}
      aria-hidden="true"
    >
      <span className="text-muted-foreground">{hover.title}</span>{" "}
      <span className="font-semibold">{hover.value}</span>
    </span>
  );
}
