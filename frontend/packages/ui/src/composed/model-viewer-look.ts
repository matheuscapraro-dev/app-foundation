/**
 * Como a peça aparece: o modo transparente (para ver furos e cavidades por dentro) e o plano de corte.
 *
 * O corte usa os planos de recorte do three.js em todos os materiais (superfície, arestas e destaques), e a
 * seção ganha uma tampa cheia, como no CAD: a peça cortada parece maciça, não uma casca oca. A tampa sai
 * do truque do stencil (o do exemplo de recorte do three.js): as faces de trás somam 1, as da frente
 * tiram 1, e onde sobra algo o plano está dentro do material.
 */
import {
  AlwaysStencilFunc,
  BackSide,
  Color,
  DecrementWrapStencilOp,
  DoubleSide,
  FrontSide,
  IncrementWrapStencilOp,
  Mesh,
  MeshBasicMaterial,
  NotEqualStencilFunc,
  Plane,
  PlaneGeometry,
  Quaternion,
  ReplaceStencilOp,
  Vector3,
  type Box3,
  type Camera,
  type Material,
  type MeshStandardMaterial,
  type Object3D,
  type Side,
  type StencilOp,
} from "three";
import { LineMaterial } from "three/addons/lines/LineMaterial.js";
import { cutPlane, fileAxisDirection, type FileAxis } from "@foundation/ui/lib/model-view";

export type Cut = { axis: FileAxis; fraction: number };

type LookContext = {
  surface: MeshStandardMaterial;
  /** Tudo que o corte recorta: superfície, arestas e destaques. */
  materials: Material[];
  /** As malhas da peça (a tampa conta com elas fechadas, como sai do motor). */
  meshes: Mesh[];
  /** Onde a tampa entra (a cena). */
  root: Object3D;
  bounds: Box3;
  radius: number;
  colors: { surface: string; accent: string };
  changed: () => void;
};

const XRAY_OPACITY = 0.28;
// A tampa fica entre a cor da peça e a de destaque: dá para ver o corte sem gritar.
const CAP_TINT = 0.45;

export function createLook(ctx: LookContext) {
  const { surface, materials, meshes, root, bounds, radius, changed } = ctx;
  const plane = new Plane();
  let active: Plane | null = null;
  const box = {
    min: bounds.min.toArray() as [number, number, number],
    max: bounds.max.toArray() as [number, number, number],
  };

  const stencil = [
    stencilMaterial(BackSide, IncrementWrapStencilOp),
    stencilMaterial(FrontSide, DecrementWrapStencilOp),
  ];
  const counters = meshes.flatMap((mesh) =>
    stencil.map((material) => {
      const counter = new Mesh(mesh.geometry, material);
      counter.renderOrder = 1;
      counter.visible = false;
      counter.raycast = () => {};
      mesh.add(counter);
      return counter;
    }),
  );
  const capMaterial = new MeshBasicMaterial({
    side: DoubleSide,
    stencilWrite: true,
    stencilRef: 0,
    stencilFunc: NotEqualStencilFunc,
    stencilFail: ReplaceStencilOp,
    stencilZFail: ReplaceStencilOp,
    stencilZPass: ReplaceStencilOp,
  });
  const capGeometry = new PlaneGeometry(radius * 4, radius * 4);
  const cap = new Mesh(capGeometry, capMaterial);
  cap.renderOrder = 2;
  cap.visible = false;
  cap.raycast = () => {};
  cap.onAfterRender = (renderer) => renderer.clearStencil();
  root.add(cap);

  const paint = (colors: { surface: string; accent: string }) =>
    capMaterial.color.lerpColors(new Color(colors.surface), new Color(colors.accent), CAP_TINT);
  paint(ctx.colors);

  return {
    /** O plano em uso (para a seleção ignorar o que foi cortado), ou nada. */
    plane: () => active,
    setCut: (cut: Cut | null) => {
      if (cut) {
        const { normal, constant } = cutPlane(cut.axis, cut.fraction, box);
        plane.set(new Vector3(...normal), constant);
        active = plane;
        cap.position.copy(plane.coplanarPoint(new Vector3()));
        cap.quaternion.setFromUnitVectors(new Vector3(0, 0, 1), plane.normal);
      } else {
        active = null;
      }
      for (const material of [...materials, ...stencil]) material.clippingPlanes = active ? [plane] : null;
      for (const counter of counters) counter.visible = Boolean(active);
      cap.visible = Boolean(active);
      changed();
    },
    setXray: (on: boolean) => {
      surface.transparent = on;
      surface.opacity = on ? XRAY_OPACITY : 1;
      surface.depthWrite = !on;
      surface.needsUpdate = true;
      changed();
    },
    setColors: (colors: { surface: string; accent: string }) => {
      paint(colors);
      changed();
    },
    dispose: () => {
      for (const counter of counters) counter.removeFromParent();
      cap.removeFromParent();
      for (const material of [...stencil, capMaterial]) material.dispose();
      capGeometry.dispose();
    },
  };
}

/** Só conta no stencil, sem desenhar cor nem profundidade. */
function stencilMaterial(side: Side, op: StencilOp): MeshBasicMaterial {
  return new MeshBasicMaterial({
    side,
    depthWrite: false,
    depthTest: false,
    colorWrite: false,
    stencilWrite: true,
    stencilFunc: AlwaysStencilFunc,
    stencilFail: op,
    stencilZFail: op,
    stencilZPass: op,
  });
}

export function cameraAxes(camera: Camera): Record<FileAxis, [number, number, number]> {
  const toCamera = new Quaternion().copy(camera.quaternion).invert();
  const direction = (axis: FileAxis) =>
    new Vector3(...fileAxisDirection(axis)).applyQuaternion(toCamera).toArray();
  return { x: direction("x"), y: direction("y"), z: direction("z") };
}

/** O preenchimento de uma face em destaque. */
export function overlayMaterial(color: string, opacity: number): MeshBasicMaterial {
  return new MeshBasicMaterial({
    color: new Color(color),
    transparent: true,
    opacity,
    side: DoubleSide,
    depthWrite: false,
  });
}

/** O traço grosso de uma aresta em destaque (por cima de tudo). */
export function lineMaterial(color: string, width: number, opacity: number): LineMaterial {
  return new LineMaterial({
    color: new Color(color).getHex(),
    linewidth: width,
    transparent: opacity < 1,
    opacity,
    depthTest: false,
  });
}
