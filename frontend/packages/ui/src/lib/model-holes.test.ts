import { describe, expect, it } from "vitest";
import { holeGroups, holeKind } from "@foundation/ui/lib/model-holes";
import type { SceneData, SceneHole } from "@foundation/ui/lib/model-scene-data";

function hole(diameter: number, depth: number, through: boolean | null): SceneHole {
  return { diameter, depth, through, axisOrigin: [0, 0, 0], axisDir: [0, 1, 0], faces: [] };
}

const data = {
  schema: "foundation.scene.v1",
  units: "mm",
  up: "y",
  summary: {},
  faces: [],
  edges: [],
  vertices: [],
  holes: [
    hole(8, 12, false),
    hole(6, 20, true),
    hole(8.0004, 12, false),
    hole(6, 20, true),
    hole(8, 20, true),
  ],
} satisfies SceneData;

describe("lista de furos", () => {
  it("junta os furos iguais e ordena do menor Ø para o maior", () => {
    expect(holeGroups(data)).toEqual([
      { diameter: 6, depth: 20, through: true, holes: [1, 3] },
      { diameter: 8, depth: 12, through: false, holes: [0, 2] },
      { diameter: 8, depth: 20, through: true, holes: [4] },
    ]);
  });

  it("sem mapa, não há lista", () => {
    expect(holeGroups(null)).toEqual([]);
  });

  it("diz o tipo do furo, e só 'Furo' quando o motor não soube", () => {
    expect([holeKind(true), holeKind(false), holeKind(null)]).toEqual(["Furo passante", "Furo cego", "Furo"]);
  });
});
