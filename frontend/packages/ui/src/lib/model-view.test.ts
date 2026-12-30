import { describe, expect, it } from "vitest";
import {
  cutPlane,
  fitDistance,
  modelViewLabels,
  viewDirection,
  type ModelView,
} from "@foundation/ui/lib/model-view";

describe("vistas e enquadramento do visualizador 3D", () => {
  it("cada vista olha de um lado da peça, com Y para cima (o glTF)", () => {
    expect(viewDirection("front")).toEqual([0, 0, 1]);
    expect(viewDirection("side")).toEqual([1, 0, 0]);
    const [x, y, z] = viewDirection("top");
    expect(y).toBeCloseTo(1, 6);
    expect(Math.abs(x) + Math.abs(z)).toBeLessThan(0.001);
    for (const view of Object.keys(modelViewLabels) as ModelView[]) {
      expect(Math.hypot(...viewDirection(view))).toBeCloseTo(1, 9);
    }
  });

  it("afasta a câmera o bastante para a peça caber, e mais numa tela em pé", () => {
    const wide = fitDistance(10, 35, 16 / 9);
    // Na horizontal sobra espaço: quem manda é o ângulo vertical de 35°.
    expect(wide).toBeCloseTo(10 / Math.sin((17.5 * Math.PI) / 180), 6);
    expect(fitDistance(10, 35, 0.5)).toBeGreaterThan(wide);
    expect(fitDistance(20, 35, 1)).toBeCloseTo(2 * fitDistance(10, 35, 1), 6);
  });

  it("o corte segue os eixos do arquivo e tira o lado de onde as vistas olham", () => {
    // Uma peça de 0 a 10 em x, 0 a 4 em y (o Z do arquivo) e −6 a 0 em z (o Y do arquivo é −z).
    const bounds = {
      min: [0, 0, -6] as [number, number, number],
      max: [10, 4, 0] as [number, number, number],
    };
    const keeps = (plane: ReturnType<typeof cutPlane>, p: [number, number, number]) =>
      plane.normal[0] * p[0] + plane.normal[1] * p[1] + plane.normal[2] * p[2] + plane.constant >= 0;

    const x = cutPlane("x", 0.5, bounds);
    expect(keeps(x, [4, 2, -3])).toBe(true);
    expect(keeps(x, [6, 2, -3])).toBe(false);

    const z = cutPlane("z", 0.25, bounds); // Z do arquivo = y do glTF; corta em 1
    expect(keeps(z, [5, 0.5, -3])).toBe(true);
    expect(keeps(z, [5, 1.5, -3])).toBe(false);

    // Y do arquivo é −z: o corte tira o lado +z (o da vista de frente), e fica de −6 a −3.
    const y = cutPlane("y", 0.5, bounds);
    expect(keeps(y, [5, 2, -4])).toBe(true);
    expect(keeps(y, [5, 2, -2])).toBe(false);

    expect(keeps(cutPlane("x", 1, bounds), [10, 4, 0])).toBe(true);
  });
});
