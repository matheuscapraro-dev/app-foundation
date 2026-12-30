import { describe, expect, it } from "vitest";
import { boundsOf, labelOf, marksOf, movedEdit, resizedEdit, type PdfEdit } from "./pdf-edit";
import { textAt, textRuns } from "./pdf-edit-text";
import { createdEdit } from "./pdf-edit-tools";

const measure = (text: string, size: number) => text.length * size * 0.5;
const page = { width: 842, height: 595 };
const note: PdfEdit = {
  id: "n",
  page: 1,
  kind: "note",
  x: 10,
  y: 20,
  text: "Ø20",
  size: 10,
  color: "#111827",
  angle: 0,
  boxed: false,
};

describe("edições do PDF", () => {
  it("põe os desvios da tolerância um em cima do outro, menores, depois da medida", () => {
    const texts = marksOf({ ...note, upper: "+0,02", lower: "0" }, measure).filter((m) => m.type === "text");
    expect(texts.map((m) => m.text)).toEqual(["Ø20", "+0,02", "0"]);
    expect(texts[1]!.x).toBe(texts[2]!.x);
    expect(texts[1]!.x).toBeGreaterThan(texts[0]!.x + measure("Ø20", 10));
    expect(texts[1]!.y).toBeLessThan(texts[2]!.y);
    expect(texts[1]!.size).toBeLessThan(10);
  });

  it("o texto em pé ocupa a área em pé e fica dentro dela", () => {
    for (const angle of [90, 270] as const) {
      const edit = { ...note, text: "comprido demais", angle };
      const box = boundsOf(edit, measure);
      expect(box.height).toBeGreaterThan(box.width);
      const [mark] = marksOf(edit, measure);
      if (mark?.type !== "text") throw new Error("sem texto");
      expect(mark.x).toBeGreaterThanOrEqual(box.x);
      expect(mark.x).toBeLessThanOrEqual(box.x + box.width);
      expect(mark.y).toBeGreaterThanOrEqual(box.y);
      expect(mark.y).toBeLessThanOrEqual(box.y + box.height);
    }
  });

  it("mover não deixa sair da página e ajustar respeita o mínimo", () => {
    expect(movedEdit(note, { x: -500, y: -500 }, page, measure)).toMatchObject({ x: 0, y: 0 });
    const erase: PdfEdit = { id: "e", page: 1, kind: "erase", area: { x: 50, y: 50, width: 20, height: 20 } };
    expect(resizedEdit(erase, { x: 0, y: 0 }, page)).toMatchObject({
      area: { x: 50, y: 50, width: 4, height: 4 },
    });
  });
});

describe("texto que o PDF já tem", () => {
  // Página comum: o y do PDF cresce para cima.
  const upright = [1, 0, 0, -1, 0, 595];
  const item = (str: string, x: number, y: number, width: number) => ({
    str,
    transform: [10, 0, 0, 10, x, y],
    width,
    height: 10,
  });

  it("junta os pedaços da mesma cota e separa o que está longe", () => {
    const runs = textRuns(
      [item("Ø", 100, 300, 7), item("20", 107, 300, 11), item("45", 200, 300, 11)],
      upright,
    );
    expect(runs.map((run) => run.text)).toEqual(["Ø20", "45"]);
    expect(textAt(runs, { x: 110, y: 292 })?.text).toBe("Ø20");
    expect(textAt(runs, { x: 160, y: 292 })).toBeNull();
  });

  it("lê a direção da cota em pé e da página girada", () => {
    const vertical = { str: "13", transform: [0, 10, -10, 0, 100, 300], width: 11, height: 10 };
    const [run] = textRuns([vertical], upright);
    expect(run?.angle).toBe(270);
    expect(run!.area.height).toBeCloseTo(11);
    // /Rotate 90: x da tela = y do PDF, y da tela = x do PDF.
    expect(textRuns([item("13", 100, 300, 11)], [0, 1, 1, 0, 0, 0])[0]?.angle).toBe(90);
  });

  it("fonte do CAD com a altura noutra escala e sem as letras: a área é a da escrita e o texto fica para digitar", () => {
    const type3 = { str: ",\u0017", transform: [6, 0, 0, 120, 100, 300], width: 11, height: 120 };
    const [run] = textRuns([type3], upright);
    expect(run?.text).toBe("");
    expect(run?.area.height).toBeLessThan(10);
  });

  it("letra por letra, com a largura informada maior que a real: a cota inteira é uma área só", () => {
    const glyphs = [0, 1.9, 5.7, 9.6, 11.5].map((offset) => ({
      str: "\u0001",
      transform: [6.93, 0, 0, 138.6, 100 + offset, 300],
      width: 6.93,
      height: 138.6,
    }));
    const runs = textRuns(glyphs, upright);
    expect(runs).toHaveLength(1);
    expect(runs[0]!.area.width).toBeCloseTo(18.4, 1);
  });

  it("não oferece a cota inclinada, que a caixa reta pegaria junto com o desenho", () => {
    const slanted = { str: "Ø5", transform: [6, 8, -8, 6, 100, 300], width: 14, height: 10 };
    expect(textRuns([slanted], upright)).toEqual([]);
  });

  it("clicar na medida com Trocar texto já traz o que estava escrito, no tamanho dela", () => {
    const runs = textRuns([item("20", 100, 300, 11)], upright);
    const at = { x: 105, y: 291 };
    const edit = createdEdit({ tool: "replace", id: "r", page: 1, size: page, from: at, to: at, runs });
    expect(edit).toMatchObject({ kind: "replace", text: "20", original: "20", size: 10, angle: 0 });
    expect(labelOf({ ...edit, text: "22" } as PdfEdit)).toBe("Texto trocado: 20 → 22");
    const away = { x: 400, y: 100 };
    expect(
      createdEdit({ tool: "replace", id: "r", page: 1, size: page, from: away, to: away, runs }),
    ).toBeNull();
  });
});
