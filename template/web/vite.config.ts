// O app é um SPA estático: o build sai em `dist/` e qualquer servidor de arquivos o serve.
//
// Os arquivos ficam num storage à parte (o R2 em produção): o navegador manda e lê os bytes direto
// lá, por links assinados. O endereço dele (VITE_STORAGE_ORIGIN) entra no CSP; sem ele, o envio e as
// miniaturas são barrados pelo navegador.
//
// A API fica em outro processo. Dois jeitos de alcançá-la, decididos por VITE_API_URL:
//   • vazio (padrão): o app chama `/api/...` na própria origem. Em desenvolvimento o Vite repassa
//     para a API local (TEMPLATEAPP_API, padrão http://localhost:5391); em produção, um proxy faz isso.
//   • `https://api.dominio`: o app chama a API direto, em outro subdomínio, com cookie e CORS.
import { createRequire } from "node:module";
import { fileURLToPath, URL } from "node:url";
import { helpContent } from "@foundation/help-content";
import babel from "@rolldown/plugin-babel";
import tailwindcss from "@tailwindcss/vite";
import react, { reactCompilerPreset } from "@vitejs/plugin-react";
import { loadEnv, type Plugin } from "vite";
import { defineConfig } from "vitest/config";
import { brand, foundationMark } from "./src/lib/brand.ts";
import { appVersion } from "./vite/app-version.ts";
import { brandAssets, type ThemeColors } from "./vite/brand-assets.ts";

const API = process.env.TEMPLATEAPP_API || "http://localhost:5391";

// As cores do tema em hexadecimal, geradas pelos tokens (`pnpm gen:tokens`).
const themeColors = createRequire(import.meta.url)("@foundation/tokens/theme-colors.json") as ThemeColors;

/** Um grupo de pedaço pelos nomes dos pacotes. A barra aceita as duas direções (Windows e Linux). */
const SLASH = "[\\\\/]";
const packages = (...names: string[]) =>
  new RegExp(
    `node_modules${SLASH}(?:\\.pnpm${SLASH}[^\\\\/]+${SLASH}node_modules${SLASH})?(${names
      .map((name) => name.replaceAll("/", SLASH).replaceAll("*", "[^\\\\/]*"))
      .join("|")})${SLASH}`,
  );

/**
 * Cabeçalhos de segurança. Como o app é estático, não há servidor nosso para enviá-los: eles
 * saem em `dist/_headers` (formato lido por Cloudflare e Netlify) e valem também no `vite preview`.
 * O CSP não libera script inline: o que precisa rodar antes do app (o tema) é um arquivo próprio.
 */
function securityHeaders(apiOrigin: string, storageOrigin: string): Plugin {
  const sources = (...origins: string[]) => origins.filter(Boolean).join(" ");
  const connect = sources("'self'", apiOrigin, storageOrigin);
  const headers: Record<string, string> = {
    "Content-Security-Policy": [
      "default-src 'self'",
      "script-src 'self'",
      "style-src 'self' 'unsafe-inline'",
      // https: as imagens de fora de um e-mail. A moldura do e-mail herda esta política; quem bloqueia
      // até a pessoa pedir ("Mostrar imagens") é a política da própria moldura (img-src data:).
      `img-src ${sources("'self'", "blob:", "data:", "https:", storageOrigin)}`,
      `media-src ${sources("'self'", "blob:", storageOrigin)}`,
      "font-src 'self'",
      `connect-src ${connect}`,
      "object-src 'none'",
      "base-uri 'self'",
      "form-action 'self'",
      "frame-ancestors 'none'",
    ].join("; "),
    "X-Content-Type-Options": "nosniff",
    "X-Frame-Options": "DENY",
    "Referrer-Policy": "strict-origin-when-cross-origin",
    "Permissions-Policy": "camera=(), microphone=(), geolocation=()",
  };

  return {
    name: "foundation:security-headers",
    config: () => ({ preview: { headers } }),
    generateBundle() {
      const lines = Object.entries(headers).map(([name, value]) => `  ${name}: ${value}`);
      this.emitFile({ type: "asset", fileName: "_headers", source: `/*\n${lines.join("\n")}\n` });
    },
  };
}

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), "VITE_");
  const apiOrigin = env.VITE_API_URL ? new URL(env.VITE_API_URL).origin : "";
  const storageOrigin = env.VITE_STORAGE_ORIGIN ? new URL(env.VITE_STORAGE_ORIGIN).origin : "";

  return {
    plugins: [
      react(),
      // React Compiler: memoização automática, sem useMemo/useCallback à mão.
      babel({ presets: [reactCompilerPreset()] }),
      tailwindcss(),
      securityHeaders(apiOrigin, storageOrigin),
      brandAssets(brand, themeColors, { foundation: foundationMark }),
      appVersion(),
      // A ajuda do app, dos arquivos Markdown de help/ (na raiz do repositório): conferida e compilada no build.
      helpContent(fileURLToPath(new URL("../help", import.meta.url))),
    ],
    resolve: { alias: { "@": fileURLToPath(new URL("./src", import.meta.url)) } },
    build: {
      outDir: "dist",
      emptyOutDir: true,
      sourcemap: false,
      target: "es2022",
      // O que toda tela usa vai para arquivos próprios, com nome estável: um deploy que só muda
      // tela não obriga o celular a baixar o React de novo. O resto (componentes de interface,
      // ícones) o empacotador divide sozinho por tela, para o login não carregar o app inteiro.
      // O tamanho de cada tela é conferido por scripts/bundle-budget.mjs.
      rolldownOptions: {
        output: {
          codeSplitting: {
            groups: [
              { name: "react", test: packages("react", "react-dom", "scheduler"), priority: 40 },
              // Roteador, cache e store. Os formulários ficam de fora: só as telas com formulário os baixam.
              {
                name: "tanstack",
                test: packages(
                  "@tanstack/*router*",
                  "@tanstack/history",
                  "@tanstack/*query*",
                  "@tanstack/*store",
                ),
                priority: 30,
              },
              {
                name: "vendor",
                test: packages("zod", "sonner", "cn", "class-variance-authority"),
                priority: 10,
              },
            ],
          },
        },
      },
    },
    server: {
      port: 5390,
      proxy: { "/api": { target: API, changeOrigin: false } },
    },
    preview: {
      port: 4390,
      proxy: { "/api": { target: API, changeOrigin: false } },
    },
    test: {
      environment: "happy-dom",
      include: ["src/**/*.test.{ts,tsx}", "vite/**/*.test.ts"],
      setupFiles: ["src/test/setup.ts"],
      css: false,
      // A casca da plataforma passa pelo Vite nas provas: assim o vi.mock (a navegação de saída, por
      // exemplo) vale também dentro dela.
      server: { deps: { inline: [/@foundation\/app-shell/] } },
      restoreMocks: true,
      // O deploy manual contém o paralelismo (máquina de trabalho ocupada); no GitHub, o padrão.
      maxWorkers: process.env.VITEST_MAX_WORKERS ? Number(process.env.VITEST_MAX_WORKERS) : undefined,
    },
  };
});
