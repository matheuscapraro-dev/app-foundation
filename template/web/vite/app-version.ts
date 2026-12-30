import { execFileSync } from "node:child_process";
import type { Plugin } from "vite";

/** O commit do build; fora de um repositório, a hora do build (basta que mude a cada deploy). */
function buildVersion(): string {
  try {
    return execFileSync("git", ["rev-parse", "--short=12", "HEAD"], { encoding: "utf8" }).trim();
  } catch {
    return Date.now().toString(36);
  }
}

/**
 * A versão do build, em dois lugares: na página (`<meta name="app-version">`, o que está aberto) e
 * em `version.json` (o que está publicado). O servidor revalida os dois a cada pedido; quando
 * diferem, o app avisa que saiu uma versão nova. Só no build: em desenvolvimento não há o que avisar.
 */
export function appVersion(version = buildVersion()): Plugin {
  return {
    name: "foundation:app-version",
    apply: "build",
    transformIndexHtml: () => [
      { tag: "meta", attrs: { name: "app-version", content: version }, injectTo: "head" },
    ],
    generateBundle() {
      this.emitFile({ type: "asset", fileName: "version.json", source: JSON.stringify({ version }) });
    },
  };
}
