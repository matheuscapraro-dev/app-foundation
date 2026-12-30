// Uma página do PDF para editar: desenhar na tela, ler o texto dela e transformar em imagem para o arquivo novo. Usa o
// motor do leitor (PDF.js) e a fonte Liberation Sans que já vai com ele: a prévia e o arquivo saem com a mesma letra.
import type { PDFDocumentProxy, PDFPageProxy } from "pdfjs-dist";
import { pdfAssetPath } from "@foundation/ui/lib/pdf-assets-path";
import {
  PAPER,
  removesContent,
  type MeasureText,
  type PdfEdit,
  type PdfPageSize,
} from "@foundation/ui/lib/pdf-edit";
import { textRuns, type PdfTextRun, type RawPdfText } from "@foundation/ui/lib/pdf-edit-text";
import type { PageImage } from "@foundation/ui/lib/pdf-edit-write";
import { documentParams, loadPdfEngine } from "@foundation/ui/lib/pdf-engine";

export const PDF_EDIT_FONT = "Foundation PDF";

export type PdfEditSource = {
  document: PDFDocumentProxy;
  bytes: Uint8Array;
  pages: (PdfPageSize & { transform: number[] })[];
  font: Uint8Array;
  measure: MeasureText;
  close: () => void;
};

/** Os mesmos 300 pontos por polegada (e o mesmo teto) do desenho sem a marca do cliente. */
const PRINT_DPI = 300;
const MAX_EDGE = 7016;
/** O canvas do Safari no iPhone vai até aqui; passar disso sai em branco, sem erro. */
const MAX_PIXELS = 16_700_000;

/** A escala da página como imagem: a de impressão, sem passar do lado e da área que o navegador aguenta. */
export function imageScale({ width, height }: PdfPageSize, maxPixels: number): number {
  return Math.min(
    PRINT_DPI / 72,
    MAX_EDGE / Math.max(width, height),
    Math.sqrt(maxPixels / (width * height)),
  );
}

const isPhone = () => /iPhone|iPad|Android/i.test(navigator.userAgent) || navigator.maxTouchPoints > 2;

async function loadFont(version: string): Promise<Uint8Array> {
  const response = await fetch(pdfAssetPath(version, "standard_fonts/LiberationSans-Regular.ttf"));
  if (!response.ok) throw new Error("font");
  const bytes = new Uint8Array(await response.arrayBuffer());
  if (![...document.fonts].some((face) => face.family.replaceAll('"', "") === PDF_EDIT_FONT)) {
    const face = new FontFace(PDF_EDIT_FONT, bytes.slice().buffer);
    await face.load();
    document.fonts.add(face);
  }
  return bytes;
}

function canvasMeasure(): MeasureText {
  const context = document.createElement("canvas").getContext("2d");
  return (text, size) => {
    if (!context) return text.length * size * 0.5;
    context.font = `100px "${PDF_EDIT_FONT}"`;
    return (context.measureText(text).width * size) / 100;
  };
}

/** Abre o PDF para editar: os bytes (que a gravação copia), as páginas e a fonte. */
export async function openPdfForEdit(src: string, signal: AbortSignal): Promise<PdfEditSource> {
  const [{ pdfjs }, response] = await Promise.all([loadPdfEngine(), fetch(src, { signal })]);
  if (!response.ok) throw new Error(`status ${response.status}`);
  const bytes = new Uint8Array(await response.arrayBuffer());
  const { url: _url, ...params } = documentParams(src, pdfjs.version);
  // O PDF.js fica com a cópia dele (manda ao worker e esvazia a nossa).
  const task = pdfjs.getDocument({ ...params, data: bytes.slice() });
  const close = () => void task.destroy();
  try {
    const [pdf, font] = await Promise.all([task.promise, loadFont(pdfjs.version)]);
    const pages = [];
    for (let number = 1; number <= pdf.numPages; number += 1) {
      const { width, height, transform } = (await pdf.getPage(number)).getViewport({ scale: 1 });
      pages.push({ width, height, transform: transform as number[] });
    }
    signal.throwIfAborted();
    return { document: pdf, bytes, pages, font, measure: canvasMeasure(), close };
  } catch (error) {
    close();
    throw error;
  }
}

export async function pageText(page: PDFPageProxy): Promise<PdfTextRun[]> {
  const content = await page.getTextContent();
  const items = content.items.filter((item) => "str" in item) as RawPdfText[];
  return textRuns(items, page.getViewport({ scale: 1 }).transform as number[]);
}

/** A página como imagem na resolução de impressão, com as áreas das edições em branco. */
export async function rasterizePage(
  pdf: PDFDocumentProxy,
  number: number,
  edits: readonly PdfEdit[],
): Promise<PageImage> {
  const page = await pdf.getPage(number);
  const size = page.getViewport({ scale: 1 });
  const viewport = page.getViewport({ scale: imageScale(size, isPhone() ? MAX_PIXELS : Infinity) });
  const canvas = document.createElement("canvas");
  canvas.width = Math.round(viewport.width);
  canvas.height = Math.round(viewport.height);
  try {
    await page.render({ canvas, viewport, intent: "print", background: PAPER }).promise;
    const context = canvas.getContext("2d");
    if (!context) throw new Error("canvas");
    context.setTransform(1, 0, 0, 1, 0, 0);
    context.fillStyle = PAPER;
    const [sx, sy] = [canvas.width / size.width, canvas.height / size.height];
    for (const { area } of edits.filter(removesContent))
      context.fillRect(area.x * sx, area.y * sy, area.width * sx, area.height * sy);
    const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, "image/jpeg", 0.92));
    if (!blob) throw new Error("canvas");
    return { bytes: new Uint8Array(await blob.arrayBuffer()), type: "image/jpeg" };
  } finally {
    canvas.width = 0;
    canvas.height = 0;
  }
}
