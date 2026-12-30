import { describe as group, expect, it } from "vitest";
import {
  describe,
  faceOfTriangle,
  formatSize,
  holeOfFace,
  measureBetween,
  sceneDataFrom,
  type ModelPick,
  type SceneData,
  type Vec3,
} from "@foundation/ui/lib/model-measure";

// Chapa 200 × 100 × 3 (no arquivo, Z para cima; aqui no glTF, Y para cima) com dois furos Ø10 passantes.
const data: SceneData = {
  schema: "foundation.scene.v1",
  units: "mm",
  up: "y",
  summary: { size: [200, 100, 3], volume: 59000, area: 41000 },
  faces: [
    { kind: "plane", area: 19843, center: [100, 3, -50], tris: [0, 10], normal: [0, 1, 0] },
    { kind: "plane", area: 19843, center: [100, 0, -50], tris: [10, 10], normal: [0, -1, 0] },
    {
      kind: "cylinder",
      area: 94,
      center: [30, 1.5, -50],
      tris: [20, 8],
      radius: 5,
      axisOrigin: [30, 0, -50],
      axisDir: [0, 1, 0],
      internal: true,
      sweep: 360,
      length: 3,
    },
    {
      kind: "cylinder",
      area: 94,
      center: [170, 1.5, -50],
      tris: [28, 8],
      radius: 5,
      axisOrigin: [170, 0, -50],
      axisDir: [0, 1, 0],
      internal: true,
      sweep: 360,
      length: 3,
    },
    { kind: "plane", area: 600, center: [0, 1.5, -50], tris: [36, 2], normal: [-1, 0, 0] },
    { kind: "plane", area: 600, center: [200, 1.5, -50], tris: [38, 2], normal: [1, 0, 0] },
  ],
  edges: [
    { kind: "line", faces: [0, 4], segs: [0, 1], length: 100, start: [0, 3, 0], end: [0, 3, -100] },
    {
      kind: "circle",
      faces: [0, 2],
      segs: [1, 8],
      length: 31.4159,
      circleCenter: [30, 3, -50],
      axisDir: [0, 1, 0],
      radius: 5,
      full: true,
    },
    {
      kind: "circle",
      faces: [0, 3],
      segs: [9, 8],
      length: 31.4159,
      circleCenter: [170, 3, -50],
      axisDir: [0, 1, 0],
      radius: 5,
      full: true,
    },
  ],
  vertices: [
    [0, 3, 0],
    [200, 3, -100],
  ],
  holes: [
    { diameter: 10, depth: 3, through: true, axisOrigin: [30, 0, -50], axisDir: [0, 1, 0], faces: [2] },
    { diameter: 10, depth: 3, through: true, axisOrigin: [170, 0, -50], axisDir: [0, 1, 0], faces: [3] },
  ],
};

group("mapa da peça", () => {
  it("só aceita o formato do motor", () => {
    expect(sceneDataFrom({ foundationScene: data })).toBe(data);
    expect(sceneDataFrom({})).toBeNull();
    expect(sceneDataFrom({ foundationScene: { schema: "outro" } })).toBeNull();
    expect(sceneDataFrom(null)).toBeNull();
  });

  it("acha a face de um triângulo e o furo de uma face", () => {
    expect(faceOfTriangle(data, 0)).toBe(0);
    expect(faceOfTriangle(data, 25)).toBe(2);
    expect(faceOfTriangle(data, 39)).toBe(5);
    expect(faceOfTriangle(data, 40)).toBeNull();
    expect(holeOfFace(data, 3)).toBe(1);
    expect(holeOfFace(data, 0)).toBeNull();
  });

  it("mostra as medidas gerais no sistema do arquivo", () => {
    expect(formatSize([200, 100, 3])).toBe("200,00 × 100,00 × 3,00 mm");
  });
});

group("um elemento", () => {
  it("furo: Ø, profundidade e quantos iguais", () => {
    const readout = describe({ kind: "hole", hole: 0, point: [35, 1.5, -50] }, data);
    expect(readout).toMatchObject({ title: "Furo passante", value: "Ø 10,00 mm", approximate: false });
    expect(readout.details).toEqual(["Profundidade 3,00 mm", "2 furos iguais na peça"]);
  });

  it("face plana: largura × altura, distância até a face oposta e área", () => {
    const readout = describe(
      { kind: "face", face: 0, point: [100, 3, -50], normal: [0, 1, 0], opposite: 1, extent: [200, 100] },
      data,
    );
    expect(readout.value).toBe("200,00 × 100,00 mm");
    expect(readout.details).toEqual(["Até a face oposta 3,00 mm", "Área 19.843 mm²"]);
  });

  it("arestas: reta pelo comprimento, círculo pelo Ø", () => {
    expect(describe({ kind: "edge", edge: 0, point: [0, 3, -10] }, data).value).toBe("100,00 mm");
    expect(describe({ kind: "edge", edge: 1, point: [35, 3, -50] }, data)).toMatchObject({
      title: "Aresta circular",
      value: "Ø 10,00 mm",
    });
  });

  it("reta diz para onde vai; círculo e arco trazem Ø, R, ângulo e centro", () => {
    expect(describe({ kind: "edge", edge: 0, point: [0, 3, -10] }, data).details).toEqual([
      "Paralela ao eixo Y",
    ]);
    expect(describe({ kind: "edge", edge: 1, point: [35, 3, -50] }, data).details).toEqual([
      "R 5,00 mm",
      "Centro X 30,00 · Y 50,00 · Z 3,00",
    ]);
    const arc = { ...data.edges[1]!, full: false, length: (Math.PI * 5) / 2 };
    const withArc = { ...data, edges: [...data.edges, arc] };
    expect(describe({ kind: "edge", edge: 3, point: [35, 3, -50] }, withArc)).toMatchObject({
      title: "Arco",
      value: "R 5,00 mm",
      details: [
        "Ø 10,00 mm",
        "Ângulo do arco 90,0°",
        "Comprimento 7,85 mm",
        "Centro X 30,00 · Y 50,00 · Z 3,00",
      ],
    });
    const slanted = {
      kind: "line" as const,
      faces: [],
      segs: [0, 1] as [number, number],
      start: [0, 0, 0] as Vec3,
      end: [30, 40, 0] as Vec3,
    };
    expect(
      describe({ kind: "edge", edge: 0, point: [0, 0, 0] }, { ...data, edges: [slanted] }),
    ).toMatchObject({
      value: "50,00 mm",
      details: ["ΔX 30,00 mm · ΔY 0,00 mm · ΔZ 40,00 mm"],
    });
  });

  it("canto em coordenadas do arquivo (Z para cima)", () => {
    expect(describe({ kind: "vertex", point: [200, 3, -100] }, data).value).toBe(
      "X 200,00 · Y 100,00 · Z 3,00",
    );
  });

  it("sem mapa, avisa que é aproximado", () => {
    expect(describe({ kind: "surface", point: [1, 2, 3], normal: [0, 1, 0] }, null).approximate).toBe(true);
  });
});

group("dois elementos", () => {
  it("entre furos, mede de eixo a eixo", () => {
    const readout = measureBetween(
      { kind: "hole", hole: 0, point: [35, 2, -50] },
      { kind: "hole", hole: 1, point: [165, 1, -50] },
      data,
    );
    expect(readout).toMatchObject({ title: "Distância entre eixos", value: "140,00 mm", approximate: false });
  });

  it("entre as bordas circulares, mede de centro a centro", () => {
    const readout = measureBetween(
      { kind: "edge", edge: 1, point: [35, 3, -50] },
      { kind: "edge", edge: 2, point: [165, 3, -50] },
      data,
    );
    expect(readout.value).toBe("140,00 mm");
    expect(readout.details).toEqual(["ΔX 140,00 mm · ΔY 0,00 mm · ΔZ 0,00 mm"]);
  });

  it("faces paralelas: a espessura, não a distância entre os cliques", () => {
    const readout = measureBetween(
      { kind: "face", face: 0, point: [10, 3, -10], normal: [0, 1, 0] },
      { kind: "face", face: 1, point: [150, 0, -90], normal: [0, -1, 0] },
      data,
    );
    expect(readout).toMatchObject({ title: "Distância entre faces", value: "3,00 mm" });
  });

  it("faces que se cruzam: o ângulo", () => {
    const readout = measureBetween(
      { kind: "face", face: 0, point: [10, 3, -10], normal: [0, 1, 0] },
      { kind: "face", face: 4, point: [0, 1, -10], normal: [-1, 0, 0] },
      data,
    );
    expect(readout).toMatchObject({ title: "Ângulo entre faces", value: "90,0°" });
  });

  it("da borda até o corpo no mesmo eixo: mede até a outra borda, não zero", () => {
    // A boca de baixo do furo 0, para o furo ter as duas bordas (como a ponta de um tubo e a outra).
    const bottom = { ...data.edges[1]!, faces: [1, 2], circleCenter: [30, 0, -50] as Vec3 };
    const both = { ...data, edges: [...data.edges, bottom] };
    const top: ModelPick = { kind: "edge", edge: 1, point: [35, 3, -50] };
    expect(
      measureBetween(top, { kind: "face", face: 2, point: [35, 0.4, -50], normal: [1, 0, 0] }, both),
    ).toMatchObject({ title: "Distância", value: "3,00 mm" });
    expect(measureBetween({ kind: "hole", hole: 0, point: [35, 0.2, -50] }, top, both).value).toBe("3,00 mm");
  });

  it("do furo até a lateral da chapa", () => {
    const readout = measureBetween(
      { kind: "hole", hole: 0, point: [35, 1, -50] },
      { kind: "face", face: 4, point: [0, 1, -20], normal: [-1, 0, 0] },
      data,
    );
    expect(readout).toMatchObject({ title: "Do eixo até a face", value: "30,00 mm" });
  });
});
