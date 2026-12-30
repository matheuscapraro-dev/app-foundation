/**
 * As bocas dos furos na tela: clicar dentro da boca de um furo escolhe o furo, mesmo quando o raio passa
 * pelo vazio dele sem tocar em nada (furo passante visto de frente).
 */
import { Vector2, Vector3, type Camera, type LineSegments } from "three";
import type { SceneData, Vec3 } from "@foundation/ui/lib/model-measure";

const MM = 1000;

type Openings = {
  data: SceneData | null;
  lines: LineSegments | null;
  camera: Camera;
  toScreen: (point: Vector3, out: Vector2) => boolean;
};

export function createHoleOpenings({ data, lines, camera, toScreen }: Openings) {
  const mm = (v: Vector3): Vec3 => [v.x * MM, v.y * MM, v.z * MM];
  // As bocas de cada furo: os círculos das bordas, agrupados pelo centro (o STEP parte o círculo em arcos).
  const rims: { hole: number; center: Vector3; points: Vector3[] }[] = [];
  if (data && lines?.geometry.index) {
    const position = lines.geometry.getAttribute("position");
    const index = lines.geometry.index;
    for (const [hole, entry] of data.holes.entries()) {
      const members = new Set(entry.faces);
      const byCenter = new Map<string, { center: Vector3; points: Vector3[] }>();
      for (const edge of data.edges) {
        if (edge.kind !== "circle" || !edge.circleCenter || !edge.faces.some((f) => members.has(f))) continue;
        const key = edge.circleCenter.map((c) => c.toFixed(3)).join(",");
        let rim = byCenter.get(key);
        if (!rim) {
          rim = { center: new Vector3(...edge.circleCenter).divideScalar(MM), points: [] };
          byCenter.set(key, rim);
        }
        const [start, count] = edge.segs;
        for (let s = start; s < start + count; s++) {
          rim.points.push(new Vector3().fromBufferAttribute(position, index.getX(s * 2)));
        }
      }
      for (const rim of byCenter.values()) if (rim.points.length >= 3) rims.push({ hole, ...rim });
    }
  }

  /** O furo cuja boca contém o cursor na tela (a mais perto da câmera), com a distância até ela. */
  const holeUnder = (cursor: Vector2) => {
    let best: { hole: number; distance: number; point: Vec3 } | null = null;
    const c2 = new Vector2();
    for (const rim of rims) {
      if (!toScreen(rim.center, c2)) continue;
      const polygon = rim.points
        .map((p) => {
          const s = new Vector2();
          toScreen(p, s);
          return s;
        })
        .sort((a, b) => Math.atan2(a.y - c2.y, a.x - c2.x) - Math.atan2(b.y - c2.y, b.x - c2.x));
      if (!insidePolygon(cursor, polygon)) continue;
      const distance = camera.position.distanceTo(rim.center);
      if (!best || distance < best.distance) best = { hole: rim.hole, distance, point: mm(rim.center) };
    }
    return best;
  };

  return holeUnder;
}

/** Ponto dentro de um polígono da tela (regra par-ímpar). */
function insidePolygon(p: Vector2, polygon: Vector2[]): boolean {
  let inside = false;
  for (let i = 0, j = polygon.length - 1; i < polygon.length; j = i++) {
    const a = polygon[i]!;
    const b = polygon[j]!;
    if (a.y > p.y !== b.y > p.y && p.x < ((b.x - a.x) * (p.y - a.y)) / (b.y - a.y) + a.x) inside = !inside;
  }
  return inside;
}
