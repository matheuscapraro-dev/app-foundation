// Confere quanto JavaScript e CSS cada tela obriga o navegador a baixar (comprimido), depois do
// build. Quebra o `check` se uma tela passar do orçamento: o tamanho só cresce em silêncio se
// ninguém estiver medindo.
//
// Uso: node scripts/bundle-budget.mjs (depois de `vite build`). Para ver os arquivos de cada
// tela: node scripts/bundle-budget.mjs --detalhe
import { readdirSync, readFileSync } from "node:fs";
import { gzipSync } from "node:zlib";

const DIST = new URL("../dist/", import.meta.url);
const ASSETS = new URL("assets/", DIST);

/**
 * Orçamentos em kB comprimidos (gzip), JavaScript + CSS. `chunks` são os arquivos que a rota baixa
 * sob demanda, além do que o index.html já carrega: o nome é o do módulo de origem (login.tsx vira
 * login-<hash>.js).
 *
 * Os limites são o tamanho medido com uma pequena folga: servem para não piorar sem perceber. Tela
 * nova entra aqui. Baixar um limite é sempre bem-vindo; subir pede uma boa razão no PR.
 */
const BUDGETS = [
  // Passou do limite de propósito? Suba para o medido arredondado para cima, no mesmo PR.
  { route: "/login", chunks: ["login"], limit: 219 },
  { route: "/register", chunks: ["register"], limit: 218 },
  { route: "/signup/finish", chunks: ["signup-finish"], limit: 238 },
  { route: "/no-access", chunks: ["no-access"], limit: 216 },
  { route: "/invite", chunks: ["invitation"], limit: 219 },
  { route: "/", chunks: ["shell", "home"], limit: 296 },
  { route: "/team", chunks: ["shell", "team"], limit: 304 },
  { route: "/settings", chunks: ["shell", "settings-layout", "account-screen"], limit: 298 },
  { route: "/settings/appearance", chunks: ["shell", "settings-layout", "settings"], limit: 293 },
  { route: "/notifications", chunks: ["shell", "notifications"], limit: 294 },
  { route: "/settings/labels", chunks: ["shell", "settings-layout", "label-settings"], limit: 301 },
  { route: "/settings/setup", chunks: ["shell", "settings-layout", "setup-screen"], limit: 293 },
  { route: "/settings/audit", chunks: ["shell", "settings-layout", "audit-settings"], limit: 323 },
];

const files = readdirSync(ASSETS);
const read = (file) => readFileSync(new URL(file, ASSETS));
const gzipKb = (file) => gzipSync(read(file)).length / 1024;

/** Os arquivos que um arquivo importa de forma estática (os dinâmicos, `import("...")`, não contam). */
function staticImports(file) {
  const source = read(file).toString("utf8");
  const imports = new Set();
  const pattern = /(?:\bimport|\bexport)\s*(?:[^"'()]*?\bfrom\s*)?["']\.\/([^"']+\.js)["']/g;
  for (const match of source.matchAll(pattern)) {
    imports.add(match[1]);
  }
  return imports;
}

function closure(entries) {
  const seen = new Set();
  const queue = [...entries];
  while (queue.length > 0) {
    const file = queue.pop();
    if (seen.has(file)) continue;
    seen.add(file);
    queue.push(...staticImports(file));
  }
  return seen;
}

function chunkFile(name) {
  // O hash do Vite tem 8 caracteres: "deal-<hash>.js" não pode casar com "deal-attachments-<hash>.js".
  const matches = files.filter((file) => new RegExp(`^${name}-[\\w-]{8}\\.js$`).test(file));
  if (matches.length !== 1) {
    throw new Error(
      `Esperava um arquivo para a tela "${name}" em dist/assets, achei ${matches.length}. ` +
        "Se a tela foi renomeada, atualize BUDGETS em scripts/bundle-budget.mjs.",
    );
  }
  return matches[0];
}

const html = readFileSync(new URL("index.html", DIST), "utf8");
const assetNames = (pattern) => [...html.matchAll(pattern)].map((match) => match[1]);
const entryScripts = assetNames(/<script[^>]+src="\/assets\/([^"]+\.js)"/g);
const styles = assetNames(/<link[^>]+rel="stylesheet"[^>]+href="\/assets\/([^"]+\.css)"/g);

if (entryScripts.length === 0) {
  throw new Error("Não achei o script de entrada em dist/index.html. O build rodou?");
}

const detail = process.argv.includes("--detalhe");
const cssKb = styles.reduce((total, file) => total + gzipKb(file), 0);
const initial = closure(entryScripts);
let failed = false;

console.log("Tamanho por tela (gzip, JavaScript + CSS)\n");

for (const { route, chunks, limit } of BUDGETS) {
  const needed = closure([...initial, ...chunks.map(chunkFile)]);
  const jsKb = [...needed].reduce((total, file) => total + gzipKb(file), 0);
  const totalKb = jsKb + cssKb;
  const over = totalKb > limit;
  failed ||= over;

  console.log(
    `${over ? "✗" : "✓"} ${route.padEnd(11)} ${totalKb.toFixed(1).padStart(6)} kB  (limite ${limit} kB; ` +
      `JS ${jsKb.toFixed(1)} + CSS ${cssKb.toFixed(1)})`,
  );

  if (detail) {
    for (const file of [...needed].sort((a, b) => gzipKb(b) - gzipKb(a))) {
      console.log(`    ${gzipKb(file).toFixed(1).padStart(6)} kB  ${file}`);
    }
  }
}

if (failed) {
  console.error(
    "\nUma ou mais telas passaram do orçamento. Rode com --detalhe para ver o que pesou; a saída " +
      "costuma ser carregar sob demanda (import dinâmico) o que a tela não usa de cara.",
  );
  process.exit(1);
}
