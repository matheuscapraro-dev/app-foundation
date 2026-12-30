/**
 * A cena do visualizador 3D, em three.js. Este módulo só é carregado quando um ModelViewer aparece na
 * tela (import dinâmico): o three.js vira um pedaço à parte do bundle e não pesa em quem não mostra peças.
 *
 * Desenha só quando algo muda (câmera, destaque, tema): parada, a peça não gasta bateria. A seleção e o
 * destaque moram em model-viewer-select; as medidas, em lib/model-measure, sempre pelo mapa da peça.
 */
import {
  Box3,
  Color,
  DirectionalLight,
  DoubleSide,
  EdgesGeometry,
  HemisphereLight,
  LineBasicMaterial,
  LineSegments,
  Mesh,
  MeshStandardMaterial,
  PerspectiveCamera,
  Scene,
  Sphere,
  Vector2,
  WebGLRenderer,
  type BufferGeometry,
  type Material,
} from "three";
import { GLTFLoader } from "three/addons/loaders/GLTFLoader.js";
import { OrbitControls } from "three/addons/controls/OrbitControls.js";
import { acceleratedRaycast } from "three-mesh-bvh";
import {
  describe as describePick,
  formatSize,
  measureBetween,
  sceneDataFrom,
  type ModelPick,
  type Readout,
  type SceneData,
  type Vec3,
} from "@foundation/ui/lib/model-measure";
import { fitDistance, viewDirection, type FileAxis, type ModelView } from "@foundation/ui/lib/model-view";
import {
  cameraAxes,
  createLook,
  lineMaterial,
  overlayMaterial,
  type Cut,
} from "@foundation/ui/composed/model-viewer-look";
import { createSelection, type PickOptions } from "@foundation/ui/composed/model-viewer-select";

export type { Cut } from "@foundation/ui/composed/model-viewer-look";
export type { PickOptions } from "@foundation/ui/composed/model-viewer-select";

export type SceneColors = { surface: string; edges: string; accent: string };

/** Um ponto da peça na tela, em pixels a partir do canto do visualizador. */
export type ScreenPoint = { x: number; y: number; visible: boolean };

/** Para onde aponta cada eixo do arquivo na tela: x para a direita, y para cima, z para quem olha. */
export type AxesOrientation = Record<FileAxis, [number, number, number]>;

export type ModelScene = {
  /** O mapa da peça, quando o modelo traz um (sem ele, as medidas são aproximadas). */
  data: SceneData | null;
  /** As medidas gerais da peça, em texto (X × Y × Z do arquivo), quando o mapa traz. */
  summary: string | null;
  setView: (view: ModelView) => void;
  setEdges: (visible: boolean) => void;
  setColors: (colors: SceneColors) => void;
  /** Corta a peça num plano ao longo de um eixo do arquivo; `null` tira o corte. */
  setCut: (cut: Cut | null) => void;
  /** Peça transparente, para ver furos e cavidades por dentro. */
  setXray: (on: boolean) => void;
  axes: () => AxesOrientation;
  /** O elemento sob o ponto da tela (coordenadas do cliente), ou nada. */
  pick: (clientX: number, clientY: number, options?: PickOptions) => ModelPick | null;
  setHover: (pick: ModelPick | null) => void;
  setSelection: (picks: ModelPick[]) => void;
  describe: (pick: ModelPick) => Readout;
  measure: (a: ModelPick, b: ModelPick) => Readout;
  /** Onde um ponto da peça (mm) aparece na tela. */
  project: (point: Vec3) => ScreenPoint;
  /** Avisa quando a câmera ou o tamanho mudam (para os rótulos acompanharem); devolve quem desliga. */
  onCameraChange: (listener: () => void) => () => void;
  resize: () => void;
  /** Leva o desenho para outro lugar da página (a tela cheia), sem recarregar a peça. */
  attach: (host: HTMLElement) => void;
  dispose: () => void;
};

const FOV = 35;
// Arestas só onde as faces fazem mais que este ângulo: os contornos da peça, sem a malha (modelo sem mapa).
const EDGE_ANGLE = 25;

export async function createModelScene(
  host: HTMLElement,
  src: string,
  colors: SceneColors,
  signal: AbortSignal,
): Promise<ModelScene> {
  const renderer = new WebGLRenderer({
    antialias: true,
    alpha: true,
    powerPreference: "low-power",
    stencil: true, // a tampa do corte
  });
  renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
  renderer.setClearColor(0x000000, 0);
  renderer.localClippingEnabled = true;
  const canvas = renderer.domElement;
  canvas.style.display = "block";
  canvas.style.width = "100%";
  canvas.style.height = "100%";
  canvas.style.touchAction = "none";

  const scene = new Scene();
  scene.add(new HemisphereLight(0xffffff, 0xb4b8c0, 1.2));
  const key = new DirectionalLight(0xffffff, 1.6);
  scene.add(key);

  const camera = new PerspectiveCamera(FOV, 1, 0.001, 1000);
  const controls = new OrbitControls(camera, canvas);
  controls.enableDamping = true;
  controls.dampingFactor = 0.12;
  controls.screenSpacePanning = true;

  // Dos dois lados: o raio que procura a face oposta sai de dentro do material.
  const surface = new MeshStandardMaterial({
    color: new Color(colors.surface),
    metalness: 0.25,
    roughness: 0.55,
    side: DoubleSide,
    polygonOffset: true,
    polygonOffsetFactor: 1,
    polygonOffsetUnits: 1,
  });
  const edgeMaterial = new LineBasicMaterial({
    color: new Color(colors.edges),
    transparent: true,
    opacity: 0.7,
  });
  const styles = {
    hover: { fill: overlayMaterial(colors.accent, 0.18), line: lineMaterial(colors.accent, 2, 0.7) },
    selection: { fill: overlayMaterial(colors.accent, 0.38), line: lineMaterial(colors.accent, 3, 1) },
  };
  const accents = [styles.hover.fill, styles.hover.line, styles.selection.fill, styles.selection.line];
  const owned: { geometries: BufferGeometry[]; materials: Material[] } = {
    geometries: [],
    materials: [surface, edgeMaterial, ...accents],
  };
  const edgeLines: LineSegments[] = [];

  let gltf;
  try {
    gltf = await new GLTFLoader().loadAsync(src);
  } catch (error) {
    renderer.dispose();
    controls.dispose();
    throw error;
  }
  if (signal.aborted) {
    renderer.dispose();
    controls.dispose();
    throw new DOMException("cancelado", "AbortError");
  }

  const model = gltf.scene;
  // Atribuídos dentro do traverse: o `as` impede o TS de estreitar para null.
  let data = null as SceneData | null;
  let body = null as Mesh | null; // a malha da peça que o mapa descreve
  let lines = null as LineSegments | null; // as arestas exatas que vêm no modelo
  const meshes: Mesh[] = [];
  model.traverse((node) => {
    data ??= sceneDataFrom(node.userData);
    if (!(node instanceof Mesh) && !(node instanceof LineSegments)) return;
    const original = node.material as Material | Material[];
    for (const material of Array.isArray(original) ? original : [original]) material.dispose();
    owned.geometries.push(node.geometry);
    if (node instanceof LineSegments) {
      node.material = edgeMaterial;
      edgeLines.push(node);
      lines ??= node;
      return;
    }
    node.material = surface;
    node.raycast = acceleratedRaycast;
    meshes.push(node);
    body ??= node;
  });
  // Modelo sem mapa (antigo ou que já era malha): as arestas saem do ângulo entre as faces.
  if (!data || !lines) {
    for (const mesh of meshes) {
      const edges = new EdgesGeometry(mesh.geometry, EDGE_ANGLE);
      owned.geometries.push(edges);
      const outline = new LineSegments(edges, edgeMaterial);
      edgeLines.push(outline);
      mesh.add(outline);
    }
  }
  scene.add(model);
  model.updateMatrixWorld(true);

  const bounds = new Box3().setFromObject(model);
  const sphere = bounds.getBoundingSphere(new Sphere());
  const center = sphere.center.clone();
  const radius = Math.max(sphere.radius, 1e-6);
  camera.near = radius / 100;
  camera.far = radius * 100;
  key.target.position.copy(center);
  scene.add(key.target);
  controls.target.copy(center);
  controls.minDistance = radius * 0.05;
  controls.maxDistance = radius * 20;

  const listeners = new Set<() => void>();
  const notify = () => {
    for (const listener of listeners) listener();
  };
  let frame = 0;
  let running = true;
  let dirty = true;
  const changed = () => {
    dirty = true;
  };
  controls.addEventListener("change", () => {
    dirty = true;
    notify();
  });
  const render = () => {
    if (!running) return;
    frame = requestAnimationFrame(render);
    controls.update();
    if (!dirty) return;
    dirty = false;
    // A luz principal sai da câmera (como uma lanterna): a face que a pessoa olha nunca fica no escuro.
    key.position.copy(camera.position);
    renderer.render(scene, camera);
  };

  const look = createLook({
    surface,
    materials: [surface, edgeMaterial, ...accents],
    meshes,
    root: scene,
    bounds,
    radius,
    colors,
    changed,
  });
  const size = new Vector2(1, 1);
  const selection = createSelection({
    canvas,
    camera,
    size,
    meshes,
    body,
    lines,
    data,
    styles,
    changed,
    clip: look.plane,
  });

  const resize = () => {
    // Mede onde o canvas está agora: a tela cheia o leva para outro lugar (attach).
    const box = canvas.parentElement ?? host;
    const width = Math.max(box.clientWidth, 1);
    const height = Math.max(box.clientHeight, 1);
    renderer.setSize(width, height, false);
    camera.aspect = width / height;
    camera.updateProjectionMatrix();
    size.set(width, height);
    styles.hover.line.resolution.set(width, height);
    styles.selection.line.resolution.set(width, height);
    dirty = true;
    notify();
  };

  const setView = (view: ModelView) => {
    const [x, y, z] = viewDirection(view);
    const distance = fitDistance(radius, FOV, camera.aspect);
    camera.position.set(center.x + x * distance, center.y + y * distance, center.z + z * distance);
    camera.up.set(0, 1, 0);
    controls.target.copy(center);
    camera.lookAt(center);
    controls.update();
    dirty = true;
    notify();
  };

  host.appendChild(canvas);
  resize();
  setView("iso");
  render();

  const summarySize = data?.summary.size;
  return {
    data,
    summary: summarySize ? formatSize(summarySize) : null,
    setView,
    setEdges: (visible) => {
      for (const edgeLine of edgeLines) edgeLine.visible = visible;
      dirty = true;
    },
    setColors: (next) => {
      surface.color.set(next.surface);
      edgeMaterial.color.set(next.edges);
      for (const material of accents) material.color.set(next.accent);
      look.setColors(next);
      dirty = true;
    },
    setCut: look.setCut,
    setXray: look.setXray,
    axes: () => cameraAxes(camera),
    pick: selection.pick,
    setHover: (p) => selection.show("hover", p ? [p] : []),
    setSelection: (picks) => selection.show("selection", picks),
    describe: (p) => describePick(selection.enrich(p), data),
    measure: (a, b) => measureBetween(a, b, data),
    project: selection.project,
    onCameraChange: (listener) => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    resize,
    attach: (next) => {
      if (canvas.parentElement !== next) next.appendChild(canvas);
      resize();
    },
    dispose: () => {
      running = false;
      cancelAnimationFrame(frame);
      listeners.clear();
      controls.dispose();
      selection.dispose();
      look.dispose();
      for (const geometry of owned.geometries) geometry.dispose();
      for (const material of owned.materials) material.dispose();
      renderer.dispose();
      canvas.remove();
    },
  };
}
