// O motor do leitor de PDF: o PDF.js da Mozilla (o mesmo do Firefox), carregado só quando um PDF é aberto. Fica fora
// do componente para a tela que tem o botão não pagar pelos ~800 KB da biblioteca.
//
// Os arquivos de apoio (o worker, os decodificadores de imagem, as fontes padrão do PDF, os mapas de caracteres) vêm
// do próprio app, em `/pdfjs/<versão>/`, publicados pelo plugin `pdfViewerAssets` (`@foundation/ui/vite/pdf-assets`)
// no vite.config.ts: nada de CDN, e o CSP `'self'` continua valendo. Com `'wasm-unsafe-eval'` no `script-src` os
// decodificadores rodam em wasm; sem ele, na versão em JavaScript, mais lenta.
import type { DocumentInitParameters } from "pdfjs-dist/types/src/display/api";
import { pdfAssetPath } from "@foundation/ui/lib/pdf-assets-path";

async function load() {
  const pdfjs = await import("pdfjs-dist");
  pdfjs.GlobalWorkerOptions.workerSrc = pdfAssetPath(pdfjs.version, "pdf.worker.min.js");
  // Os componentes do leitor (páginas, busca, links) leem a biblioteca de `globalThis.pdfjsLib`.
  (globalThis as { pdfjsLib?: unknown }).pdfjsLib = pdfjs;
  const [viewer] = await Promise.all([
    import("pdfjs-dist/web/pdf_viewer.mjs"),
    import("pdfjs-dist/web/pdf_viewer.css"),
  ]);
  return { pdfjs, viewer };
}

export type PdfEngine = Awaited<ReturnType<typeof load>>;

let engine: Promise<PdfEngine> | null = null;

/** A biblioteca, baixada uma vez por sessão. Se o download falhar, a próxima abertura tenta de novo. */
export function loadPdfEngine(): Promise<PdfEngine> {
  engine ??= load().catch((error: unknown) => {
    engine = null;
    throw error;
  });
  return engine;
}

/** Adianta o download da biblioteca (ao passar o mouse no botão que abre o PDF). Falha aqui não é erro. */
export const preloadPdfEngine = () => void loadPdfEngine().catch(() => undefined);

/**
 * Como o PDF é lido. Um pedido inteiro, sem pedaços (`Range`): os arquivos chegam por um redirecionamento para um
 * link assinado do storage, que não aceita esse cabeçalho de outra origem, e o link vence em minutos.
 */
export function documentParams(url: string, version: string): DocumentInitParameters {
  return {
    url,
    disableRange: true,
    disableAutoFetch: true,
    enableXfa: false,
    wasmUrl: pdfAssetPath(version, "wasm/"),
    standardFontDataUrl: pdfAssetPath(version, "standard_fonts/"),
    cMapUrl: pdfAssetPath(version, "cmaps/"),
    cMapPacked: true,
    iccUrl: pdfAssetPath(version, "iccs/"),
  };
}
