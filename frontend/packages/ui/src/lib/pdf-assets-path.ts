// Onde o app serve os arquivos de apoio do leitor de PDF. Um lugar só, usado pelo plugin do Vite (que publica) e pelo
// leitor (que pede): os dois lados não podem discordar.

export const PDF_ASSETS_BASE = "/pdfjs/";

/** `/pdfjs/6.5.438/wasm/openjpeg.wasm`: o caminho de um arquivo de apoio da versão do PDF.js. */
export const pdfAssetPath = (version: string, file: string) => `${PDF_ASSETS_BASE}${version}/${file}`;
