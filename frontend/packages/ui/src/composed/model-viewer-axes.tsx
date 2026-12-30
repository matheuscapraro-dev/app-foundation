import { useEffect, useState } from "react";
import type { AxesOrientation, ModelScene } from "@foundation/ui/composed/model-viewer-scene";
import type { FileAxis } from "@foundation/ui/lib/model-view";

const SIZE = 52;
const ARM = 17;
// As cores de costume do CAD: X vermelho, Y verde, Z azul.
const tone: Record<FileAxis, string> = {
  x: "text-tag-red-strong",
  y: "text-tag-green-strong",
  z: "text-tag-blue-strong",
};

/**
 * Os eixos do arquivo no canto da peça, girando com a câmera: depois de girar à vontade, a pessoa ainda
 * sabe onde é o X, o Y e o Z do desenho (os mesmos das medidas do cartão). Só mostra; não se clica.
 */
export function AxesIndicator({ scene }: { scene: ModelScene }) {
  const [axes, setAxes] = useState<{ scene: ModelScene; value: AxesOrientation } | null>(null);

  useEffect(() => {
    let pending = 0;
    const update = () => {
      cancelAnimationFrame(pending);
      pending = requestAnimationFrame(() => setAxes({ scene, value: scene.axes() }));
    };
    update();
    const off = scene.onCameraChange(update);
    return () => {
      cancelAnimationFrame(pending);
      off();
    };
  }, [scene]);

  if (axes?.scene !== scene) return null;
  const center = SIZE / 2;
  // Os eixos que apontam para longe são desenhados antes, para o da frente ficar por cima.
  const order = (Object.entries(axes.value) as [FileAxis, [number, number, number]][]).sort(
    (a, b) => a[1][2] - b[1][2],
  );
  return (
    <svg
      width={SIZE}
      height={SIZE}
      viewBox={`0 0 ${SIZE} ${SIZE}`}
      className="pointer-events-none absolute bottom-2 left-2 rounded-full bg-background/70"
      aria-hidden="true"
    >
      {order.map(([axis, [x, y]]) => {
        const end = { x: center + x * ARM, y: center - y * ARM };
        const label = { x: center + x * (ARM + 7), y: center - y * (ARM + 7) };
        return (
          <g key={axis} className={tone[axis]}>
            <line x1={center} y1={center} x2={end.x} y2={end.y} stroke="currentColor" strokeWidth={2} />
            <text
              x={label.x}
              y={label.y}
              fill="currentColor"
              fontSize={9}
              fontWeight={600}
              textAnchor="middle"
              dominantBaseline="central"
            >
              {axis.toUpperCase()}
            </text>
          </g>
        );
      })}
    </svg>
  );
}
