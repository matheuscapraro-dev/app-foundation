// Imprimir o PDF pelo próprio app: cada página vira uma imagem na resolução de impressão e a janela de impressão do
// navegador mostra só elas. É o caminho do leitor do Firefox; não depende do leitor embutido do navegador (que falta
// em muitos celulares) nem de moldura, então vale com o CSP `'self'` dos apps.
import type { PDFDocumentProxy } from "pdfjs-dist";

/** A resolução da impressão (pontos por polegada); o PDF mede em 72. */
const PRINT_DPI = 150;

/** O teto de pontos por página: uma prancha A0 a 150 dpi não cabe na memória de um celular. */
const MAX_PIXELS = 16_000_000;

/** Acima disto, imprimir daqui demora e pesa: melhor o leitor do navegador ou o arquivo baixado. */
export const PDF_PRINT_MAX_PAGES = 100;

const HOST = "data-pdf-print";

export type PdfPrintOptions = {
  rotation?: number;
  /** Quantas páginas já estão prontas, para a tela mostrar o andamento. */
  onProgress?: (done: number, total: number) => void;
  signal?: AbortSignal;
};

/** A escala que dá a resolução de impressão sem passar do teto de pontos. */
export function printScale(width: number, height: number): number {
  const wanted = PRINT_DPI / 72;
  const pixels = width * height * wanted * wanted;
  return pixels <= MAX_PIXELS ? wanted : wanted * Math.sqrt(MAX_PIXELS / pixels);
}

const toBlob = (canvas: HTMLCanvasElement) =>
  new Promise<Blob>((resolve, reject) =>
    canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error("canvas")))),
  );

/** O que vai para o papel: só as páginas do PDF, uma por folha, no tamanho da primeira. Na tela, nada aparece. */
const printStyle = (width: number, height: number) => `
  [${HOST}] { display: none; }
  @media print {
    @page { size: ${width}pt ${height}pt; margin: 0; }
    html, body { margin: 0 !important; padding: 0 !important; background: #fff !important; }
    body > *:not([${HOST}]) { display: none !important; }
    [${HOST}] { display: block; }
    [${HOST}] img { display: block; width: 100%; height: auto; break-after: page; break-inside: avoid; }
    [${HOST}] img:last-of-type { break-after: auto; }
  }`;

/**
 * Prepara as páginas e abre a janela de impressão. Resolve quando a janela abre; rejeita se uma página não desenhar
 * ou se `signal` cancelar (a pessoa fechou o documento no meio).
 */
export async function printPdf(document: PDFDocumentProxy, options: PdfPrintOptions = {}): Promise<void> {
  const { rotation = 0, onProgress, signal } = options;
  const page = globalThis.document;
  page.querySelectorAll(`[${HOST}]`).forEach((old) => old.remove());

  const host = page.createElement("div");
  host.setAttribute(HOST, "");
  host.setAttribute("aria-hidden", "true");
  const urls: string[] = [];
  const cleanup = () => {
    urls.forEach((url) => URL.revokeObjectURL(url));
    host.remove();
  };

  try {
    let sheet = { width: 595, height: 842 };
    for (let number = 1; number <= document.numPages; number += 1) {
      signal?.throwIfAborted();
      const pdfPage = await document.getPage(number);
      const turn = (pdfPage.rotate + rotation) % 360;
      const size = pdfPage.getViewport({ scale: 1, rotation: turn });
      if (number === 1) sheet = { width: size.width, height: size.height };
      const viewport = pdfPage.getViewport({ scale: printScale(size.width, size.height), rotation: turn });
      const canvas = page.createElement("canvas");
      canvas.width = Math.floor(viewport.width);
      canvas.height = Math.floor(viewport.height);
      await pdfPage.render({ canvas, viewport, intent: "print" }).promise;
      const url = URL.createObjectURL(await toBlob(canvas));
      urls.push(url);
      // Solta a memória do desenho antes da próxima página.
      canvas.width = 0;
      canvas.height = 0;
      const image = page.createElement("img");
      image.src = url;
      await image.decode();
      host.append(image);
      onProgress?.(number, document.numPages);
    }
    signal?.throwIfAborted();

    const style = page.createElement("style");
    style.textContent = printStyle(sheet.width, sheet.height);
    host.prepend(style);
    page.body.append(host);
  } catch (error) {
    cleanup();
    throw error;
  }

  window.addEventListener("afterprint", cleanup, { once: true });
  window.print();
}
