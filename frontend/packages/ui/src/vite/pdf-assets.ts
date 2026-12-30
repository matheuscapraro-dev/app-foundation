/// <reference types="node" />
// Os arquivos de apoio do leitor de PDF (o worker do PDF.js, os decodificadores de imagem em wasm, as fontes padrão
// do PDF, os mapas de caracteres e o perfil de cor), servidos pelo próprio app em `/pdfjs/<versão>/`: nada de CDN e
// o CSP `'self'` continua valendo. O nome leva a versão, então o navegador pode guardar para sempre.
//
// No app: `plugins: [pdfViewerAssets()]` no vite.config.ts. No `vite dev` os arquivos saem da pasta do pacote; no
// build, vão para `dist/pdfjs/<versão>/`. O leitor (`lib/pdf-engine`) pede exatamente esses endereços.
import { readdirSync, readFileSync, statSync } from "node:fs";
import { createRequire } from "node:module";
import { dirname, join, relative, sep } from "node:path";
import { PDF_ASSETS_BASE, pdfAssetPath } from "@foundation/ui/lib/pdf-assets-path";

/** Só o que o leitor usa; o resto do pacote (a versão legada, os mapas de fonte) fica de fora. */
const FOLDERS = ["wasm", "standard_fonts", "cmaps", "iccs"] as const;

/** O worker vai como `.js`: servidor que não conhece `.mjs` entregaria o tipo errado e o navegador recusaria. */
const WORKER = { from: "build/pdf.worker.min.mjs", to: "pdf.worker.min.js" } as const;

type DevServer = {
  middlewares: {
    use: (
      handler: (
        request: { url?: string },
        response: { setHeader: (name: string, value: string) => void; end: (body: Buffer) => void },
        next: () => void,
      ) => void,
    ) => void;
  };
};

type EmitContext = { emitFile: (file: { type: "asset"; fileName: string; source: Uint8Array }) => string };

/** Um plugin do Vite (o tipo é estrutural, para o pacote não depender do Vite). */
export type PdfViewerAssetsPlugin = {
  name: string;
  configureServer: (server: DevServer) => void;
  generateBundle: (this: EmitContext) => void;
};

const TYPES: Record<string, string> = {
  ".js": "text/javascript",
  ".wasm": "application/wasm",
  ".ttf": "font/ttf",
  ".pfb": "application/octet-stream",
  ".bcmap": "application/octet-stream",
  ".icc": "application/vnd.iccprofile",
};

function packageInfo() {
  const require = createRequire(import.meta.url);
  const manifest = require.resolve("pdfjs-dist/package.json");
  const { version } = JSON.parse(readFileSync(manifest, "utf8")) as { version: string };
  return { root: dirname(manifest), version };
}

/** Cada arquivo publicado: o caminho no app (sem a base) e onde está no pacote. */
function assetFiles(root: string): { path: string; source: string }[] {
  const files: { path: string; source: string }[] = [{ path: WORKER.to, source: join(root, WORKER.from) }];
  for (const folder of FOLDERS) {
    const base = join(root, folder);
    for (const name of readdirSync(base)) {
      const source = join(base, name);
      // As licenças ficam no pacote; o que vai ao navegador são só os arquivos de dados.
      if (statSync(source).isFile() && !name.startsWith("LICENSE")) {
        files.push({ path: relative(root, source).split(sep).join("/"), source });
      }
    }
  }
  return files;
}

export function pdfViewerAssets(): PdfViewerAssetsPlugin {
  const { root, version } = packageInfo();
  const files = new Map(assetFiles(root).map((file) => [pdfAssetPath(version, file.path), file.source]));

  return {
    name: "foundation-pdf-viewer-assets",
    configureServer(server) {
      server.middlewares.use((request, response, next) => {
        const path = request.url?.split("?")[0] ?? "";
        const source = path.startsWith(PDF_ASSETS_BASE) ? files.get(path) : undefined;
        if (!source) return next();
        // O tipo vem do nome publicado (o worker sai como `.js`), não do arquivo no pacote.
        const extension = path.slice(path.lastIndexOf("."));
        response.setHeader("Content-Type", TYPES[extension] ?? "application/octet-stream");
        response.setHeader("Cache-Control", "no-cache");
        response.end(readFileSync(source));
      });
    },
    generateBundle() {
      for (const [path, source] of files) {
        this.emitFile({ type: "asset", fileName: path.slice(1), source: readFileSync(source) });
      }
    },
  };
}
