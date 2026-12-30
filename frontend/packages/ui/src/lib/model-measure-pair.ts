/**
 * A medida entre dois elementos do visualizador 3D ("Medir até outro" ou Shift + clique), escolhida pelo
 * que eles são: faces paralelas dão a espessura, furos e bordas circulares medem pelo eixo ou pelo centro.
 */

import { formatAngle, formatMm, toFileAxes } from "@foundation/ui/lib/model-format";
import type { Readout } from "@foundation/ui/lib/model-measure";
import type { ModelPick, SceneData, Vec3 } from "@foundation/ui/lib/model-scene-data";
import {
  angleBetween,
  dot,
  footOnLine,
  length,
  parallel,
  scale,
  sub,
  unit,
} from "@foundation/ui/lib/model-vector";

// Abaixo disto (mm) a medida entre dois elementos diferentes é zero: eles estão no mesmo eixo ou plano.
const COINCIDENT = 1e-3;

/** O que um elemento oferece para medir: um ponto, uma reta (eixo ou aresta reta) ou um plano. */
type Primitive =
  | { kind: "point"; point: Vec3 }
  | { kind: "line"; origin: Vec3; direction: Vec3; near: Vec3 }
  | { kind: "plane"; origin: Vec3; normal: Vec3; near: Vec3 };

function primitiveOf(pick: ModelPick, data: SceneData | null): Primitive {
  if (!data || pick.kind === "surface" || pick.kind === "vertex") return { kind: "point", point: pick.point };
  if (pick.kind === "hole") {
    const hole = data.holes[pick.hole]!;
    return { kind: "line", origin: hole.axisOrigin, direction: hole.axisDir, near: pick.point };
  }
  if (pick.kind === "edge") {
    const edge = data.edges[pick.edge]!;
    if (edge.kind === "line" && edge.start && edge.end) {
      return { kind: "line", origin: edge.start, direction: sub(edge.end, edge.start), near: pick.point };
    }
    // Uma aresta circular mede pelo centro: é assim que se cota a distância entre furos.
    if (edge.kind === "circle" && edge.circleCenter) return { kind: "point", point: edge.circleCenter };
    return { kind: "point", point: pick.point };
  }
  const face = data.faces[pick.face]!;
  if (face.kind === "plane" && face.normal) {
    return { kind: "plane", origin: face.center, normal: face.normal, near: pick.point };
  }
  if ((face.kind === "cylinder" || face.kind === "cone" || face.kind === "torus") && face.axisDir) {
    const origin = face.axisOrigin ?? face.apex;
    if (origin) return { kind: "line", origin, direction: face.axisDir, near: pick.point };
  }
  if (face.kind === "sphere" && face.sphereCenter) return { kind: "point", point: face.sphereCenter };
  return { kind: "point", point: pick.point };
}

function distanceReadout(title: string, from: Vec3, to: Vec3, approximate: boolean): Readout {
  const [dx, dy, dz] = toFileAxes(sub(to, from)).map(Math.abs) as Vec3;
  const details = [`ΔX ${formatMm(dx)} · ΔY ${formatMm(dy)} · ΔZ ${formatMm(dz)}`];
  return { title, value: formatMm(length(sub(to, from))), details, approximate, from, to };
}

function angleReadout(title: string, a: Vec3, b: Vec3, from: Vec3, to: Vec3): Readout {
  return { title, value: formatAngle(angleBetween(a, b)), details: [], approximate: false, from, to };
}

/**
 * A medida entre dois elementos, escolhida pelo que eles são (faces paralelas, eixos de furos, pontos...).
 *
 * Dois elementos no mesmo eixo (a borda de um tubo e o corpo dele, o furo e a sua boca) dariam zero, que
 * não diz nada: aí a face ou o furo mede pela borda circular dele mais perto do clique, e a medida vira a
 * distância entre os centros (o comprimento do tubo, a profundidade do furo).
 */
export function measureBetween(a: ModelPick, b: ModelPick, data: SceneData | null): Readout {
  const readout = measurePrimitives(a, b, data);
  if (!data || !readout.from || !readout.to || length(sub(readout.to, readout.from)) > COINCIDENT)
    return readout;
  for (const [side, other] of [
    [b, a],
    [a, b],
  ] as const) {
    const rim = nearestRim(side, other, data);
    if (rim) return side === b ? measurePrimitives(a, rim, data) : measurePrimitives(rim, b, data);
  }
  return readout;
}

/** A borda circular de uma face ou furo mais perto do ponto clicado, fora do eixo do outro elemento. */
function nearestRim(pick: ModelPick, other: ModelPick, data: SceneData): ModelPick | null {
  const faces = pick.kind === "face" ? [pick.face] : pick.kind === "hole" ? data.holes[pick.hole]!.faces : [];
  const keep = primitiveOf(other, data);
  let best: { edge: number; distance: number } | null = null;
  for (const [index, edge] of data.edges.entries()) {
    if (edge.kind !== "circle" || !edge.circleCenter || !edge.faces.some((face) => faces.includes(face)))
      continue;
    if (keep.kind === "point" && length(sub(edge.circleCenter, keep.point)) <= COINCIDENT) continue;
    const distance = length(sub(edge.circleCenter, pick.point));
    if (!best || distance < best.distance) best = { edge: index, distance };
  }
  return best ? { kind: "edge", edge: best.edge, point: data.edges[best.edge]!.circleCenter! } : null;
}

function measurePrimitives(a: ModelPick, b: ModelPick, data: SceneData | null): Readout {
  const approximate = !data || a.kind === "surface" || b.kind === "surface";
  const pa = primitiveOf(a, data);
  const pb = primitiveOf(b, data);
  // Ordem fixa (ponto, reta, plano) para tratar cada par uma vez só.
  const order = { point: 0, line: 1, plane: 2 };
  const [p, q] = order[pa.kind] <= order[pb.kind] ? [pa, pb] : [pb, pa];

  if (p.kind === "point" && q.kind === "point") {
    return distanceReadout("Distância", p.point, q.point, approximate);
  }
  if (p.kind === "point" && q.kind === "line") {
    return distanceReadout(
      "Distância até o eixo",
      p.point,
      footOnLine(p.point, q.origin, q.direction),
      approximate,
    );
  }
  if (p.kind === "point" && q.kind === "plane") {
    const n = unit(q.normal);
    const to = sub(p.point, scale(n, dot(sub(p.point, q.origin), n)));
    return distanceReadout("Distância até a face", p.point, to, approximate);
  }
  if (p.kind === "line" && q.kind === "line") {
    if (parallel(p.direction, q.direction)) {
      const from = footOnLine(p.near, p.origin, p.direction);
      return distanceReadout(
        "Distância entre eixos",
        from,
        footOnLine(from, q.origin, q.direction),
        approximate,
      );
    }
    return angleReadout("Ângulo", p.direction, q.direction, p.near, q.near);
  }
  if (p.kind === "line" && q.kind === "plane") {
    const n = unit(q.normal);
    if (Math.abs(dot(unit(p.direction), n)) < 1e-3) {
      const from = footOnLine(p.near, p.origin, p.direction);
      const to = sub(from, scale(n, dot(sub(from, q.origin), n)));
      return distanceReadout("Do eixo até a face", from, to, approximate);
    }
    const angle = 90 - angleBetween(p.direction, n);
    return {
      title: "Ângulo com a face",
      value: formatAngle(angle),
      details: [],
      approximate,
      from: p.near,
      to: q.near,
    };
  }
  if (p.kind === "plane" && q.kind === "plane") {
    if (parallel(p.normal, q.normal)) {
      const n = unit(p.normal);
      const to = sub(q.near, scale(n, dot(sub(q.near, p.origin), n)));
      return distanceReadout("Distância entre faces", to, q.near, approximate);
    }
    return angleReadout("Ângulo entre faces", p.normal, q.normal, p.near, q.near);
  }
  return distanceReadout("Distância", a.point, b.point, true);
}
