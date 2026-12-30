import { readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { inflateSync } from "node:zlib";
import { degrees, PDFDocument, PDFName, PDFRawStream, StandardFonts } from "@cantoo/pdf-lib";
import { getDocument } from "pdfjs-dist/legacy/build/pdf.mjs";
import { describe, expect, it, vi } from "vitest";
import type { PdfEdit } from "./pdf-edit";
import { textRuns, type RawPdfText } from "./pdf-edit-text";
import { writePdf } from "./pdf-edit-write";

const require = createRequire(import.meta.url);
const font = new Uint8Array(
  readFileSync(require.resolve("pdfjs-dist/standard_fonts/LiberationSans-Regular.ttf")),
);
const PIXEL = Uint8Array.from(
  atob("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="),
  (c) => c.charCodeAt(0),
);
const rasterize = vi.fn(async () => ({ bytes: PIXEL, type: "image/png" as const }));

async function drawing({ rotate = 0 } = {}) {
  const pdf = await PDFDocument.create();
  const letter = await pdf.embedFont(StandardFonts.Helvetica);
  for (const text of ["MEDIDA-SECRETA", "Segunda folha"]) {
    const page = pdf.addPage([600, 400]);
    page.drawText(text, { x: 100, y: 200, size: 12, font: letter });
    page.setRotation(degrees(rotate));
  }
  pdf.setAuthor("Cliente Ltda");
  // Um link da segunda folha para a primeira: copiar a segunda não pode trazer a primeira junto.
  const [first, second] = pdf.getPages();
  const link = pdf.context.obj({
    Type: "Annot",
    Subtype: "Link",
    Rect: [0, 0, 10, 10],
    Dest: [first!.ref, "Fit"],
    P: second!.ref,
  });
  second!.node.set(PDFName.of("Annots"), pdf.context.obj([pdf.context.register(link)]));
  return pdf.save();
}

const open = (bytes: Uint8Array) => getDocument({ data: bytes.slice(), verbosity: 0 }).promise;
async function sizes(bytes: Uint8Array) {
  const pdf = await open(bytes);
  return Promise.all(
    Array.from({ length: pdf.numPages }, async (_, index) => {
      const { width, height, transform } = (await pdf.getPage(index + 1)).getViewport({ scale: 1 });
      return { width, height, transform: transform as number[] };
    }),
  );
}
async function runsOf(bytes: Uint8Array, number: number) {
  const page = await (await open(bytes)).getPage(number);
  const { items } = await page.getTextContent();
  return textRuns(items as RawPdfText[], page.getViewport({ scale: 1 }).transform as number[]);
}
/** Tudo o que há dentro do arquivo, com os blocos descompactados. */
async function insides(bytes: Uint8Array) {
  const pdf = await PDFDocument.load(bytes, { updateMetadata: false });
  return pdf.context
    .enumerateIndirectObjects()
    .map(([, object]) => {
      if (!(object instanceof PDFRawStream)) return object.toString();
      try {
        return `${object.dict.toString()} ${inflateSync(object.contents).toString("latin1")}`;
      } catch {
        return object.dict.toString();
      }
    })
    .join("\n");
}
const hex = (text: string) => Buffer.from(text, "latin1").toString("hex").toUpperCase();

const note = (page: number): PdfEdit => ({
  id: `n${page}`,
  page,
  kind: "note",
  x: 40,
  y: 30,
  text: "Ø20 ±0,02 ≤ atenção",
  size: 12,
  color: "#c2410c",
  angle: 0,
  boxed: true,
});

describe("gravar o PDF editado", () => {
  it("a página que só ganhou nota segue em vetor, com a nota no lugar", async () => {
    rasterize.mockClear();
    const source = await drawing();
    const out = await writePdf({
      source,
      edits: [note(1)],
      pages: await sizes(source),
      font,
      rasterize,
      title: "PDX-0001",
    });
    expect(rasterize).not.toHaveBeenCalled();
    const runs = await runsOf(out, 1);
    expect(runs.map((run) => run.text)).toContain("MEDIDA-SECRETA");
    const written = runs.find((run) => run.text.includes("Ø20 ±0,02 ≤ atenção"));
    expect(written?.area.x).toBeCloseTo(46, 0);
    expect(written?.area.y).toBeGreaterThan(30);
    expect(written?.area.y).toBeLessThan(45);
    expect(await insides(out)).not.toContain("Cliente Ltda");
  });

  it.each([90, 180, 270])(
    "na página girada %i°, a nota sai em pé e no mesmo lugar da tela",
    async (rotate) => {
      const source = await drawing({ rotate });
      const out = await writePdf({
        source,
        edits: [note(1)],
        pages: await sizes(source),
        font,
        rasterize,
        title: "x",
      });
      const written = (await runsOf(out, 1)).find((run) => run.text.includes("Ø20"));
      expect(written?.angle).toBe(0);
      expect(written?.area.x).toBeCloseTo(46, 0);
      expect(written?.area.y).toBeLessThan(45);
    },
  );

  it("o texto trocado some do arquivo inteiro, mesmo com outra página apontando para ele", async () => {
    rasterize.mockClear();
    const source = await drawing();
    expect(await insides(source)).toContain(hex("MEDIDA-SECRETA"));
    const edit: PdfEdit = {
      id: "r",
      page: 1,
      kind: "replace",
      area: { x: 95, y: 185, width: 120, height: 20 },
      text: "Ø22",
      original: "MEDIDA-SECRETA",
      size: 12,
      color: "#111827",
      angle: 0,
    };
    const out = await writePdf({
      source,
      edits: [edit],
      pages: await sizes(source),
      font,
      rasterize,
      title: "PDX-0001",
    });
    expect(rasterize).toHaveBeenCalledExactlyOnceWith(1, [edit]);
    const all = await insides(out);
    expect(all).not.toContain(hex("MEDIDA-SECRETA"));
    expect(all).not.toContain("MEDIDA-SECRETA");
    expect((await runsOf(out, 1)).map((run) => run.text)).toEqual(["Ø22"]);
    expect((await runsOf(out, 2)).map((run) => run.text)).toEqual(["Segunda folha"]);
  });

  it("a revisão vai na margem de todas as páginas, mesmo nas que não mudaram", async () => {
    const source = await drawing({ rotate: 90 });
    const stamp = "Rev. 2 · 24/12/2026";
    const pages = await sizes(source);
    const out = await writePdf({ source, edits: [], pages, font, rasterize, title: "x", stamp });
    for (const number of [1, 2]) {
      const written = (await runsOf(out, number)).find((run) => run.text === stamp);
      expect(written?.angle).toBe(0);
      expect(written!.area.y).toBeGreaterThan(pages[0]!.height - 20);
    }
  });

  it("arquivo que não dá para copiar sai inteiro como imagem", async () => {
    rasterize.mockClear();
    const pages = await sizes(await drawing());
    const out = await writePdf({
      source: new Uint8Array([1, 2, 3]),
      edits: [],
      pages,
      font,
      rasterize,
      title: "x",
    });
    expect(rasterize).toHaveBeenCalledTimes(2);
    expect((await open(out)).numPages).toBe(2);
  });
});
