/**
 * A seleção na cena 3D: o que está sob o cursor, o destaque e o que completa a leitura de uma face.
 *
 * O raio do mouse acha o triângulo (acelerado pelo three-mesh-bvh, montado no primeiro uso), o mapa da
 * peça diz de que face ele é, e as arestas e cantos daquela face perto do cursor (em pixels) ganham do
 * clique na face: é assim que se pega uma aresta fina sem mira de cirurgião.
 */
import {
  BufferAttribute,
  BufferGeometry,
  Mesh,
  Raycaster,
  Vector2,
  Vector3,
  type Camera,
  type LineSegments,
  type MeshBasicMaterial,
  type Object3D,
  type Plane,
} from "three";
import { LineSegments2 } from "three/addons/lines/LineSegments2.js";
import { LineSegmentsGeometry } from "three/addons/lines/LineSegmentsGeometry.js";
import type { LineMaterial } from "three/addons/lines/LineMaterial.js";
import { MeshBVH } from "three-mesh-bvh";
import { createHoleOpenings } from "@foundation/ui/composed/model-viewer-holes";
import {
  faceOfTriangle,
  holeOfFace,
  type ModelPick,
  type SceneData,
  type Vec3,
} from "@foundation/ui/lib/model-measure";

export const MM = 1000; // o glTF está em metros; o mapa e as medidas, em milímetros
// Quanto perto (em pixels) o cursor precisa estar de uma aresta ou de um canto para pegá-lo. O dedo é
// grosso: no toque, a folga dobra.
const SNAP_PX = { mouse: { edge: 7, vertex: 11 }, touch: { edge: 16, vertex: 22 } };

/** Como escolher: `touch` dá mais folga; `edges` pega sempre a aresta mais perto (reta, círculo, arco). */
export type PickOptions = { touch?: boolean; edges?: boolean };

export type SelectionContext = {
  canvas: HTMLCanvasElement;
  camera: Camera;
  /** Tamanho da tela do visualizador, em pixels (atualizado pela cena). */
  size: Vector2;
  meshes: Mesh[];
  body: Mesh | null;
  lines: LineSegments | null;
  data: SceneData | null;
  styles: {
    hover: { fill: MeshBasicMaterial; line: LineMaterial };
    selection: { fill: MeshBasicMaterial; line: LineMaterial };
  };
  changed: () => void;
  /** O plano de corte em uso: o que ficou do lado cortado não se escolhe. */
  clip: () => Plane | null;
};

type Layer = "hover" | "selection";

export function createSelection(ctx: SelectionContext) {
  const { camera, size, meshes, body, lines, data } = ctx;
  const raycaster = new Raycaster();
  (raycaster as Raycaster & { firstHitOnly?: boolean }).firstHitOnly = true;
  let bvhReady = false;
  const ensureBvh = () => {
    if (bvhReady) return;
    bvhReady = true;
    // Montada no primeiro uso, não ao abrir: quem só olha a peça não paga a conta.
    // `indirect`: a BVH não reordena os triângulos da malha; as faixas `tris` do mapa contam com a ordem
    // original, e o `faceIndex` do raio tem de ser o do arquivo.
    for (const mesh of meshes) mesh.geometry.boundsTree = new MeshBVH(mesh.geometry, { indirect: true });
  };

  const edgesByFace = new Map<number, number[]>();
  for (const [index, edge] of (data?.edges ?? []).entries()) {
    for (const face of edge.faces) {
      const list = edgesByFace.get(face);
      if (list) list.push(index);
      else edgesByFace.set(face, [index]);
    }
  }

  const toScreen = (point: Vector3, out: Vector2) => {
    const p = point.clone().project(camera);
    out.set(((p.x + 1) / 2) * size.x, ((1 - p.y) / 2) * size.y);
    return p.z < 1;
  };
  const mm = (v: Vector3): Vec3 => [v.x * MM, v.y * MM, v.z * MM];

  const pick = (clientX: number, clientY: number, options: PickOptions = {}): ModelPick | null => {
    const rect = ctx.canvas.getBoundingClientRect();
    const cursor = new Vector2(clientX - rect.left, clientY - rect.top);
    const ndc = new Vector2((cursor.x / rect.width) * 2 - 1, -(cursor.y / rect.height) * 2 + 1);
    ensureBvh();
    raycaster.setFromCamera(ndc, camera);
    const plane = ctx.clip();
    const hit = firstHit(plane);
    // Clicar na boca do furo é clicar no furo, mesmo que o raio passe por dentro dele sem tocar nada.
    const under = holeUnder(cursor);
    const opening = under && (!plane || kept(plane, under.point)) ? under : null;
    if (opening && (!hit || opening.distance < hit.distance)) {
      // Só arestas: a boca do furo vale pelo círculo dela.
      const rim = options.edges && lines ? snap(data!.holes[opening.hole]!.faces, cursor, options) : null;
      return rim ?? { kind: "hole", hole: opening.hole, point: opening.point };
    }
    if (!hit) return null;
    const n = hit.face
      ? hit.face.normal.clone().transformDirection(hit.object.matrixWorld)
      : new Vector3(0, 1, 0);
    const normal: Vec3 = [n.x, n.y, n.z];
    const face =
      data && hit.object === body && hit.faceIndex != null ? faceOfTriangle(data, hit.faceIndex) : null;
    if (!data || face === null) return { kind: "surface", point: mm(hit.point), normal };
    const snapped = lines ? snap([face], cursor, options) : null;
    if (snapped) return snapped;
    const hole = holeOfFace(data, face);
    if (hole !== null) return { kind: "hole", hole, point: mm(hit.point) };
    return { kind: "face", face, point: mm(hit.point), normal };
  };

  /** O primeiro toque do raio na peça que sobrou do corte (sem corte, a BVH para no primeiro). */
  const firstHit = (plane: Plane | null) => {
    if (!plane) return raycaster.intersectObjects(meshes, false)[0];
    const flags = raycaster as Raycaster & { firstHitOnly?: boolean };
    flags.firstHitOnly = false;
    const hits = raycaster.intersectObjects(meshes, false);
    flags.firstHitOnly = true;
    return hits.find((hit) => plane.distanceToPoint(hit.point) >= -1e-9);
  };
  const kept = (plane: Plane, point: Vec3) =>
    plane.distanceToPoint(new Vector3(...point).divideScalar(MM)) >= -1e-9;

  const holeUnder = createHoleOpenings({ data, lines, camera, toScreen });

  const snap = (faces: number[], cursor: Vector2, options: PickOptions): ModelPick | null => {
    const radius = options.edges ? { edge: Infinity, vertex: 0 } : SNAP_PX[options.touch ? "touch" : "mouse"];
    const position = lines!.geometry.getAttribute("position");
    const index = lines!.geometry.getIndex();
    if (!index) return null;
    const [va, vb, a2, b2] = [new Vector3(), new Vector3(), new Vector2(), new Vector2()];
    let edge: { index: number; distance: number; point: Vec3 } | null = null;
    let vertex: { distance: number; point: Vec3 } | null = null;
    for (const edgeIndex of new Set(faces.flatMap((face) => edgesByFace.get(face) ?? []))) {
      const [start, count] = data!.edges[edgeIndex]!.segs;
      for (let s = start; s < start + count; s++) {
        va.fromBufferAttribute(position, index.getX(s * 2));
        vb.fromBufferAttribute(position, index.getX(s * 2 + 1));
        if (!toScreen(va, a2) || !toScreen(vb, b2)) continue;
        const t = segmentParameter(cursor, a2, b2);
        const distance = cursor.distanceTo(a2.clone().lerp(b2, t));
        if (distance < (edge?.distance ?? radius.edge)) {
          edge = { index: edgeIndex, distance, point: mm(va.clone().lerp(vb, t)) };
        }
        // As pontas da polilinha da aresta são os cantos da peça.
        const ends = [
          s === start ? ([va, a2] as const) : null,
          s === start + count - 1 ? ([vb, b2] as const) : null,
        ];
        for (const end of ends) {
          if (!end) continue;
          const d = cursor.distanceTo(end[1]);
          if (d < (vertex?.distance ?? radius.vertex))
            vertex = { distance: d, point: nearestVertex(mm(end[0])) };
        }
      }
    }
    if (vertex) return { kind: "vertex", point: vertex.point };
    if (edge) return { kind: "edge", edge: edge.index, point: edge.point };
    return null;
  };

  /** O canto exato do mapa mais perto de um ponto da polilinha (a malha está em float32). */
  const nearestVertex = (point: Vec3): Vec3 => {
    let best = point;
    let bestDistance = Infinity;
    for (const vertex of data?.vertices ?? []) {
      const d = Math.hypot(vertex[0] - point[0], vertex[1] - point[1], vertex[2] - point[2]);
      if (d < bestDistance) {
        bestDistance = d;
        best = vertex;
      }
    }
    return bestDistance < 0.05 ? best : point;
  };

  // ------------------------------------------------------------------------------------------ destaque

  const layers: Record<Layer, Object3D[]> = { hover: [], selection: [] };
  const clear = (layer: Layer) => {
    for (const object of layers[layer]) {
      object.removeFromParent();
      (object as Mesh).geometry?.dispose();
    }
    layers[layer] = [];
  };

  const facesOf = (p: ModelPick): number[] => {
    if (!data) return [];
    if (p.kind === "face") return [p.face];
    if (p.kind === "hole") return data.holes[p.hole]!.faces;
    return [];
  };

  const highlight = (p: ModelPick, layer: Layer) => {
    const style = ctx.styles[layer];
    const faces = facesOf(p);
    if (faces.length && body?.geometry.index) {
      const source = body.geometry.index.array;
      const parts: number[] = [];
      for (const face of faces) {
        const [start, count] = data!.faces[face]!.tris;
        for (let i = start * 3; i < (start + count) * 3; i++) parts.push(source[i]!);
      }
      const geometry = new BufferGeometry();
      geometry.setAttribute("position", body.geometry.getAttribute("position"));
      geometry.setIndex(new BufferAttribute(new Uint32Array(parts), 1));
      const overlay = new Mesh(geometry, style.fill);
      overlay.renderOrder = 1;
      body.add(overlay);
      layers[layer].push(overlay);
    }
    if (p.kind === "edge" && lines?.geometry.index) {
      const position = lines.geometry.getAttribute("position");
      const index = lines.geometry.index;
      const [start, count] = data!.edges[p.edge]!.segs;
      const points: number[] = [];
      for (let s = start; s < start + count; s++) {
        for (const k of [index.getX(s * 2), index.getX(s * 2 + 1)]) {
          points.push(position.getX(k), position.getY(k), position.getZ(k));
        }
      }
      const geometry = new LineSegmentsGeometry();
      geometry.setPositions(points);
      const overlay = new LineSegments2(geometry, style.line);
      overlay.renderOrder = 2;
      lines.add(overlay);
      layers[layer].push(overlay);
    }
  };

  const show = (layer: Layer, picks: ModelPick[]) => {
    clear(layer);
    for (const p of picks) highlight(p, layer);
    ctx.changed();
  };

  // ------------------------------------------------------------------------------------------ leitura

  /** Completa a leitura de uma face plana: largura × altura no plano e a face do outro lado do material. */
  const enrich = (p: ModelPick): ModelPick => {
    if (p.kind !== "face" || !data || !body) return p;
    const face = data.faces[p.face]!;
    if (face.kind !== "plane" || !face.normal) return p;
    const n = new Vector3(...face.normal).normalize();
    ensureBvh();
    raycaster.set(new Vector3(...p.point).divideScalar(MM).addScaledVector(n, -1e-6), n.clone().negate());
    // Pula a própria face (o raio nasce colado nela).
    raycaster.near = 1e-5;
    const hit = raycaster.intersectObject(body, false)[0];
    raycaster.near = 0;
    const opposite = hit?.faceIndex != null ? faceOfTriangle(data, hit.faceIndex) : null;
    return { ...p, opposite: opposite === p.face ? null : opposite, extent: planeExtent(p.face, n) };
  };

  const planeExtent = (faceIndex: number, n: Vector3): [number, number] | undefined => {
    if (!body?.geometry.index) return undefined;
    // O eixo "largura" acompanha a aresta reta mais comprida da face; sem aresta reta, um eixo qualquer.
    let u = Math.abs(n.x) < 0.9 ? new Vector3(1, 0, 0) : new Vector3(0, 1, 0);
    let longest = 0;
    for (const edgeIndex of edgesByFace.get(faceIndex) ?? []) {
      const edge = data!.edges[edgeIndex]!;
      if (edge.kind === "line" && edge.start && edge.end && (edge.length ?? 0) > longest) {
        longest = edge.length ?? 0;
        u = new Vector3(...edge.end).sub(new Vector3(...edge.start));
      }
    }
    u.addScaledVector(n, -u.dot(n)).normalize();
    const v = new Vector3().crossVectors(n, u);
    const position = body.geometry.getAttribute("position");
    const index = body.geometry.index;
    const [start, count] = data!.faces[faceIndex]!.tris;
    let [uMin, uMax, vMin, vMax] = [Infinity, -Infinity, Infinity, -Infinity];
    const p = new Vector3();
    for (let i = start * 3; i < (start + count) * 3; i++) {
      p.fromBufferAttribute(position, index.getX(i));
      const [pu, pv] = [p.dot(u), p.dot(v)];
      [uMin, uMax, vMin, vMax] = [
        Math.min(uMin, pu),
        Math.max(uMax, pu),
        Math.min(vMin, pv),
        Math.max(vMax, pv),
      ];
    }
    if (!Number.isFinite(uMin)) return undefined;
    const [width, height] = [(uMax - uMin) * MM, (vMax - vMin) * MM];
    return width >= height ? [width, height] : [height, width];
  };

  const project = (point: Vec3) => {
    const out = new Vector2();
    const visible = toScreen(new Vector3(...point).divideScalar(MM), out);
    return { x: out.x, y: out.y, visible };
  };

  return {
    pick,
    show,
    enrich,
    project,
    dispose: () => {
      clear("hover");
      clear("selection");
      for (const mesh of meshes) mesh.geometry.boundsTree = undefined;
    },
  };
}

/** Onde, de 0 a 1, o segmento a→b passa mais perto de `p` (tudo em pixels). */
function segmentParameter(p: Vector2, a: Vector2, b: Vector2): number {
  const dx = b.x - a.x;
  const dy = b.y - a.y;
  const lengthSq = dx * dx + dy * dy;
  if (lengthSq === 0) return 0;
  return Math.min(1, Math.max(0, ((p.x - a.x) * dx + (p.y - a.y) * dy) / lengthSq));
}
