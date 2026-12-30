/**
 * As contas do visualizador 3D que não dependem do three.js: de onde a câmera olha em cada vista e a que
 * distância a peça cabe inteira na tela. Separadas para serem provadas sem WebGL.
 *
 * O GLB do motor de análise 3D vem com Y para cima (o padrão do glTF; o CAD tem Z para cima): a vista de
 * cima olha de +Y, a de frente de +Z e a lateral de +X.
 */

export type ModelView = "iso" | "front" | "top" | "side";

export const modelViewLabels: Record<ModelView, string> = {
  iso: "Isométrica",
  front: "Frente",
  top: "Topo",
  side: "Lateral",
};

/** Direção (unitária) do centro da peça até a câmera. */
export function viewDirection(view: ModelView): [number, number, number] {
  switch (view) {
    case "front":
      return [0, 0, 1];
    case "top":
      // Um nada inclinado: olhar exatamente ao longo do "para cima" da câmera deixa a rotação indefinida.
      return normalize([0, 1, 0.0001]);
    case "side":
      return [1, 0, 0];
    case "iso":
      return normalize([1, 1, 1]);
  }
}

/**
 * Distância da câmera ao centro para uma esfera de raio `radius` caber na tela (a esfera já sobra em volta
 * da peça, então a margem padrão é 1). Usa o menor
 * dos dois ângulos de visão (o vertical, ou o horizontal numa tela em pé).
 */
export function fitDistance(radius: number, verticalFovDegrees: number, aspect: number, margin = 1): number {
  const vertical = (verticalFovDegrees * Math.PI) / 180;
  const horizontal = 2 * Math.atan(Math.tan(vertical / 2) * aspect);
  const fov = Math.min(vertical, horizontal);
  return (Math.max(radius, 1e-6) / Math.sin(fov / 2)) * margin;
}

function normalize([x, y, z]: [number, number, number]): [number, number, number] {
  const length = Math.hypot(x, y, z);
  return [x / length, y / length, z / length];
}

// ------------------------------------------------------------------------------------------------ corte

/** Os eixos do arquivo (Z para cima), que é como a pessoa conhece a peça. */
export type FileAxis = "x" | "y" | "z";

/** A direção de um eixo do arquivo no sistema do glTF (Y para cima): X → x, Y → −z, Z → y. */
export function fileAxisDirection(axis: FileAxis): [number, number, number] {
  switch (axis) {
    case "x":
      return [1, 0, 0];
    case "y":
      return [0, 0, -1];
    case "z":
      return [0, 1, 0];
  }
}

type Bounds = { min: [number, number, number]; max: [number, number, number] };

/**
 * O plano de corte no formato do three.js (`normal · p + constant ≥ 0` fica), perpendicular a um eixo
 * do arquivo. Sai sempre a parte do lado de onde as vistas prontas olham (+x, +y e +z do glTF), para o
 * corte aparecer de frente; `fraction` (0 a 1) é quanto da peça fica. Com 1, a peça inteira.
 */
export function cutPlane(
  axis: FileAxis,
  fraction: number,
  bounds: Bounds,
): { normal: [number, number, number]; constant: number } {
  const direction = fileAxisDirection(axis).map(Math.abs) as [number, number, number];
  const [low, high] = axisRange(direction, bounds);
  const at = low + (high - low) * Math.min(1, Math.max(0, fraction));
  return {
    normal: direction.map((value) => (value === 0 ? 0 : -value)) as [number, number, number],
    constant: at,
  };
}

/** Onde a peça começa e termina ao longo de uma direção de eixo (1 numa coordenada só). */
function axisRange(direction: [number, number, number], { min, max }: Bounds): [number, number] {
  const k = direction.indexOf(1);
  return [min[k]!, max[k]!];
}
