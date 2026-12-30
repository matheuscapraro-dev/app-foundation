/**
 * As medidas do visualizador 3D, sem three.js: o que dizer de um elemento clicado e a medida entre dois.
 *
 * Os números saem do mapa da peça que o motor de análise 3D grava no `model.glb`
 * (`extras.foundationScene`, schema `foundation.scene.v1`): tipo e parâmetros exatos de cada face, aresta e
 * furo, no sistema do glTF (Y para cima) e em milímetros. Sem o mapa (modelo antigo ou arquivo que já era
 * malha), só sobra o ponto clicado na malha, e a medida vem marcada como aproximada.
 */

import { holeKind, sameHole } from "@foundation/ui/lib/model-holes";
import type { ModelPick, SceneData, SceneEdge, Vec3 } from "@foundation/ui/lib/model-scene-data";

export type {
  ModelPick,
  SceneData,
  SceneEdge,
  SceneFace,
  SceneHole,
  Vec3,
} from "@foundation/ui/lib/model-scene-data";
export { faceOfTriangle, holeOfFace, sceneDataFrom } from "@foundation/ui/lib/model-scene-data";

/** A leitura de um elemento ou de uma medida: título, valor principal e detalhes, já em texto. */
export type Readout = {
  title: string;
  value: string;
  details: string[];
  approximate: boolean;
  /** Para medidas entre dois elementos: o segmento que a cota desenha, em mm. */
  from?: Vec3;
  to?: Vec3;
};

import {
  formatAngle,
  formatArea,
  formatMm,
  formatPoint,
  mmFormat,
  toFileAxes,
} from "@foundation/ui/lib/model-format";

export { formatMm, formatSize, toFileAxes } from "@foundation/ui/lib/model-format";
export { measureBetween } from "@foundation/ui/lib/model-measure-pair";

import { dot, length, parallel, sub, unit } from "@foundation/ui/lib/model-vector";

// ---------------------------------------------------------------------------------------------- um elemento

export function describe(pick: ModelPick, data: SceneData | null): Readout {
  if (!data || pick.kind === "surface") {
    return { title: "Ponto", value: formatPoint(pick.point), details: [], approximate: true };
  }
  switch (pick.kind) {
    case "hole":
      return describeHole(data, pick.hole);
    case "edge":
      return describeEdge(data.edges[pick.edge]!);
    case "vertex":
      return { title: "Canto", value: formatPoint(pick.point), details: [], approximate: false };
    case "face":
      return describeFace(data, pick);
  }
}

function describeHole(data: SceneData, index: number): Readout {
  const hole = data.holes[index]!;
  const title = holeKind(hole.through);
  const same = data.holes.filter((other) => sameHole(other, hole)).length;
  const details = [`Profundidade ${formatMm(hole.depth)}`];
  if (same > 1) details.push(`${same} furos iguais na peça`);
  return { title, value: `Ø ${formatMm(hole.diameter)}`, details, approximate: false };
}

function describeEdge(edge: SceneEdge): Readout {
  if (edge.kind === "circle" && edge.radius !== undefined) {
    const center = edge.circleCenter ? [`Centro ${formatPoint(edge.circleCenter)}`] : [];
    if (edge.full) {
      return {
        title: "Aresta circular",
        value: `Ø ${formatMm(edge.radius * 2)}`,
        details: [`R ${formatMm(edge.radius)}`, ...center],
        approximate: false,
      };
    }
    const details = [`Ø ${formatMm(edge.radius * 2)}`];
    if (edge.length !== undefined) {
      details.push(`Ângulo do arco ${formatAngle((edge.length / edge.radius) * (180 / Math.PI))}`);
      details.push(`Comprimento ${formatMm(edge.length)}`);
    }
    return {
      title: "Arco",
      value: `R ${formatMm(edge.radius)}`,
      details: [...details, ...center],
      approximate: false,
    };
  }
  if (edge.kind === "line" && edge.start && edge.end) {
    return {
      title: "Aresta reta",
      value: formatMm(edge.length ?? length(sub(edge.end, edge.start))),
      details: [lineDirection(sub(edge.end, edge.start))],
      approximate: false,
    };
  }
  return {
    title: edge.kind === "ellipse" ? "Aresta elíptica" : edge.kind === "line" ? "Aresta reta" : "Aresta",
    value: edge.length !== undefined ? formatMm(edge.length) : "—",
    details: edge.length !== undefined && edge.kind !== "line" ? ["Comprimento ao longo da curva"] : [],
    approximate: false,
  };
}

/** Para onde vai uma reta: o eixo do arquivo, quando é paralela a um; senão, quanto anda em cada eixo. */
function lineDirection(direction: Vec3): string {
  const [dx, dy, dz] = toFileAxes(direction).map(Math.abs) as Vec3;
  const total = Math.hypot(dx, dy, dz) || 1;
  const axis = (["X", "Y", "Z"] as const).find((_, i) => [dx, dy, dz][i]! / total > 1 - 1e-6);
  if (axis) return `Paralela ao eixo ${axis}`;
  return `ΔX ${formatMm(dx)} · ΔY ${formatMm(dy)} · ΔZ ${formatMm(dz)}`;
}

function describeFace(data: SceneData, pick: Extract<ModelPick, { kind: "face" }>): Readout {
  const face = data.faces[pick.face]!;
  const area = `Área ${formatArea(face.area)}`;
  switch (face.kind) {
    case "plane": {
      const details: string[] = [];
      const opposite = pick.opposite != null ? data.faces[pick.opposite] : undefined;
      if (
        opposite?.kind === "plane" &&
        opposite.normal &&
        face.normal &&
        parallel(face.normal, opposite.normal)
      ) {
        const gap = Math.abs(dot(sub(opposite.center, face.center), unit(face.normal)));
        details.push(`Até a face oposta ${formatMm(gap)}`);
      }
      if (pick.extent) {
        details.push(area);
        const [width, height] = pick.extent;
        return {
          title: "Face plana",
          value: `${mmFormat.format(width)} × ${formatMm(height)}`,
          details,
          approximate: false,
        };
      }
      return { title: "Face plana", value: formatArea(face.area), details, approximate: false };
    }
    case "cylinder": {
      const radius = face.radius ?? 0;
      if ((face.sweep ?? 360) < 180) {
        return {
          title: face.internal ? "Arredondamento interno" : "Arredondamento",
          value: `R ${formatMm(radius)}`,
          details: [area],
          approximate: false,
        };
      }
      return {
        title: face.internal ? "Cilindro interno" : "Cilindro",
        value: `Ø ${formatMm(radius * 2)}`,
        details: [
          `R ${formatMm(radius)}`,
          ...(face.length !== undefined ? [`Comprimento ${formatMm(face.length)}`] : []),
        ],
        approximate: false,
      };
    }
    case "cone":
      return {
        title: "Cone",
        value: `Ângulo ${formatAngle((face.halfAngle ?? 0) * 2)}`,
        details: [area],
        approximate: false,
      };
    case "sphere":
      return {
        title: "Esfera",
        value: `Ø ${formatMm((face.radius ?? 0) * 2)}`,
        details: [area],
        approximate: false,
      };
    case "torus":
      return {
        title: "Arredondamento",
        value: `R ${formatMm(face.minorRadius ?? 0)}`,
        details: [area],
        approximate: false,
      };
    case "other":
      return { title: "Superfície", value: formatArea(face.area), details: [], approximate: false };
  }
}
