/**
 * O mapa da peça que o motor de análise 3D grava no `model.glb` (`extras.foundationScene`, schema
 * `foundation.scene.v1` no foundation-geometry): tipo e parâmetros exatos de cada face, aresta, canto e furo, no
 * sistema do glTF (Y para cima) e em milímetros, com as faixas de triângulos e de segmentos na malha.
 */

export type Vec3 = [number, number, number];

export type SceneFace = {
  kind: "plane" | "cylinder" | "cone" | "sphere" | "torus" | "other";
  area: number;
  center: Vec3;
  tris: [number, number];
  normal?: Vec3;
  radius?: number;
  axisOrigin?: Vec3;
  axisDir?: Vec3;
  internal?: boolean;
  sweep?: number;
  length?: number;
  apex?: Vec3;
  halfAngle?: number;
  refRadius?: number;
  sphereCenter?: Vec3;
  majorRadius?: number;
  minorRadius?: number;
};

export type SceneEdge = {
  kind: "line" | "circle" | "ellipse" | "other";
  faces: number[];
  segs: [number, number];
  length?: number;
  start?: Vec3;
  end?: Vec3;
  circleCenter?: Vec3;
  axisDir?: Vec3;
  radius?: number;
  full?: boolean;
};

export type SceneHole = {
  diameter: number;
  depth: number;
  through: boolean | null;
  axisOrigin: Vec3;
  axisDir: Vec3;
  faces: number[];
};

export type SceneData = {
  schema: "foundation.scene.v1";
  units: "mm";
  up: "y";
  summary: { size?: Vec3; volume?: number; area?: number };
  faces: SceneFace[];
  edges: SceneEdge[];
  vertices: Vec3[];
  holes: SceneHole[];
};

/** O que foi clicado. `point` é onde, em mm no sistema do glTF. */
export type ModelPick =
  | {
      kind: "face";
      face: number;
      point: Vec3;
      normal: Vec3;
      /** A face do outro lado do material, achada por um raio do ponto clicado para dentro da peça. */
      opposite?: number | null;
      /** Face plana: largura × altura no próprio plano, em mm. */
      extent?: [number, number];
    }
  | { kind: "hole"; hole: number; point: Vec3 }
  | { kind: "edge"; edge: number; point: Vec3 }
  | { kind: "vertex"; point: Vec3 }
  | { kind: "surface"; point: Vec3; normal: Vec3 };

/** Lê o mapa da peça de `userData` do glTF; qualquer coisa fora do formato vira `null` (modelo antigo). */
export function sceneDataFrom(userData: unknown): SceneData | null {
  const data = (userData as { foundationScene?: unknown } | null)?.foundationScene as SceneData | undefined;
  if (
    !data ||
    data.schema !== "foundation.scene.v1" ||
    !Array.isArray(data.faces) ||
    !Array.isArray(data.edges)
  ) {
    return null;
  }
  return data;
}

/** A face de um triângulo da malha: as faixas `tris` estão em ordem, então é uma busca binária. */
export function faceOfTriangle(data: SceneData, triangle: number): number | null {
  let lo = 0;
  let hi = data.faces.length - 1;
  while (lo <= hi) {
    const mid = (lo + hi) >> 1;
    const [start, count] = data.faces[mid]!.tris;
    if (triangle < start) hi = mid - 1;
    else if (triangle >= start + count) lo = mid + 1;
    else return mid;
  }
  return null;
}

/** O furo de uma face, se ela faz parte de um. */
export function holeOfFace(data: SceneData, face: number): number | null {
  const index = data.holes.findIndex((hole) => hole.faces.includes(face));
  return index < 0 ? null : index;
}
