// Gera generated/theme.css, generated/tokens.ts e generated/theme-colors.json a partir de src/tokens.json.
// Rode com `pnpm gen:tokens`. Os arquivos gerados são commitados; o CI confere se estão em dia.
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, resolve as resolvePath } from "node:path";
import { fileURLToPath } from "node:url";
import { flatten, paletteNames, resolve, themeColors, toCss, toHex } from "./lib.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const tokens = JSON.parse(readFileSync(resolvePath(here, "../src/tokens.json"), "utf8"));
const outDir = resolvePath(here, "../generated");

const HEADER = "/* Gerado de src/tokens.json por scripts/generate.mjs. Não edite à mão. */";

const declarations = (group, name = (path) => path.join("-")) =>
  flatten(group).map(
    ([path, token]) => `  --${name(path)}: ${toCss(token.$type, resolve(tokens, token.$value))};`,
  );

const block = (selector, lines) => `${selector} {\n${lines.join("\n")}\n}`;

// O tema claro é o padrão e `dark` usa a classe do shadcn. Uma paleta (identidade visual de
// cliente) entra por `data-theme="<nome>"`, no <html> ou num pedaço da tela (a amostra da paleta
// nas preferências), e redefine só algumas cores, no claro e no escuro. `data-theme="default"`
// devolve a paleta padrão a um pedaço da tela que está dentro de outra.
const themeNames = ["light", "dark"];
const palettes = paletteNames(tokens);
const colorNames = flatten(tokens.theme.light).map(([path]) => path.join("-"));

for (const name of themeNames) {
  const missing = colorNames.filter((color) => !(color in tokens.theme[name]));
  if (missing.length > 0) {
    throw new Error(`O tema "${name}" não define: ${missing.join(", ")}`);
  }
}
for (const palette of palettes) {
  const [light, dark] = themeNames.map((mode) =>
    flatten(tokens.theme[palette][mode]).map(([path]) => path.join("-")),
  );
  const unknown = [...light, ...dark].filter((color) => !colorNames.includes(color));
  if (unknown.length > 0) {
    throw new Error(`A paleta "${palette}" redefine cores que não existem: ${unknown.join(", ")}`);
  }
  const fonts = Object.keys(tokens.typography.font).filter((key) => !key.startsWith("$"));
  const unknownFonts = flatten(tokens.theme[palette].font ?? {}).filter(
    ([path]) => !fonts.includes(path.join("-")),
  );
  if (unknownFonts.length > 0) {
    throw new Error(
      `A paleta "${palette}" redefine fontes que não existem: ${unknownFonts.map(([path]) => path.join("-")).join(", ")}`,
    );
  }
  // O que a paleta muda no claro precisa mudar também no escuro, senão a cor clara vaza para o escuro.
  if (light.join() !== dark.join()) {
    throw new Error(
      `A paleta "${palette}" precisa redefinir as mesmas cores, na mesma ordem, no claro e no escuro.`,
    );
  }
}

const darkSelector = (scope) => `.dark${scope}, .dark ${scope}`;

const css = [
  HEADER,
  // Expõe os tokens como utilitários do Tailwind: `bg-primary`, `font-heading`, `shadow-sm`, `duration-fast`...
  // Tudo passa por uma variável do :root, para um tema de cliente poder trocar qualquer valor.
  block("@theme inline", [
    ...colorNames.map((color) => `  --color-${color}: var(--${color});`),
    ...flatten(tokens.typography.font).map(
      ([path]) => `  --font-${path.join("-")}: var(--font-family-${path.join("-")});`,
    ),
    ...flatten(tokens.elevation).map(
      ([path]) => `  --shadow-${path.join("-")}: var(--elevation-${path.join("-")});`,
    ),
    "  --radius-sm: calc(var(--radius) * 0.6);",
    "  --radius-md: calc(var(--radius) * 0.8);",
    "  --radius-lg: var(--radius);",
    "  --radius-xl: calc(var(--radius) * 1.4);",
    "  --radius-2xl: calc(var(--radius) * 1.8);",
    "  --radius-3xl: calc(var(--radius) * 2.2);",
    "  --radius-4xl: calc(var(--radius) * 2.6);",
    ...flatten(tokens.motion.duration).map(
      ([path]) => `  --duration-${path.join("-")}: var(--duration-${path.join("-")});`,
    ),
    ...flatten(tokens.motion.ease).map(
      ([path]) => `  --ease-${path.join("-")}: var(--ease-${path.join("-")});`,
    ),
  ]),
  block(':root, [data-theme="default"]', declarations(tokens.theme.light)),
  block(":root", [
    `  --radius: ${toCss(tokens.shape.radius.$type, tokens.shape.radius.$value)};`,
    ...declarations(tokens.typography.font, (path) => `font-family-${path.join("-")}`),
    ...declarations(tokens.elevation, (path) => `elevation-${path.join("-")}`),
    ...declarations(tokens.density.comfortable),
    ...declarations(tokens.motion.duration, (path) => `duration-${path.join("-")}`),
    ...declarations(tokens.motion.ease, (path) => `ease-${path.join("-")}`),
  ]),
  block('.dark, .dark [data-theme="default"]', declarations(tokens.theme.dark)),
  // O escuro da paleta tem seletor mais específico que o claro, então ganha dele no <html> escuro.
  // A fonte da paleta (se ela tiver uma) vale nos dois modos, então vai só no bloco do claro.
  ...palettes.flatMap((palette) => [
    block(`[data-theme="${palette}"]`, [
      ...declarations(tokens.theme[palette].light),
      ...declarations(tokens.theme[palette].font ?? {}, (path) => `font-family-${path.join("-")}`),
    ]),
    block(darkSelector(`[data-theme="${palette}"]`), declarations(tokens.theme[palette].dark)),
  ]),
  block('[data-density="compact"]', declarations(tokens.density.compact)),
].join("\n\n");

const union = (values) => values.map((value) => `"${value}"`).join(" | ");
const ts = [
  HEADER.replace("/*", "//").replace(" */", ""),
  `/** Cores semânticas disponíveis como utilitário do Tailwind (ex.: \`bg-\${ColorToken}\`). */`,
  `export type ColorToken = ${union(colorNames)};`,
  `export const colorTokens = ${JSON.stringify(colorNames)} as const satisfies readonly ColorToken[];`,
  `export type ThemeName = ${union(themeNames)};`,
  `export const themeNames = ${JSON.stringify(themeNames)} as const satisfies readonly ThemeName[];`,
  `/** Identidades visuais que a pessoa pode escolher; "default" é a do produto. */`,
  `export type Palette = ${union(["default", ...palettes])};`,
  `export const palettes = ${JSON.stringify(["default", ...palettes])} as const satisfies readonly Palette[];`,
  `export type Density = ${union(Object.keys(tokens.density).filter((key) => !key.startsWith("$")))};`,
  "",
].join("\n");

// As cores opacas dos temas claro e escuro em hexadecimal, para o que fica fora do CSS (manifesto
// do PWA, `theme-color`, ícone). As translúcidas ficam de fora: não têm hexadecimal que sirva sozinho.
// Cada paleta vem completa (o padrão com o que ela redefine por cima), em `palettes`.
const hexColors = (palette) =>
  Object.fromEntries(
    themeNames.map((mode) => [
      mode,
      Object.fromEntries(
        Object.entries(themeColors(tokens, mode, palette))
          .map(([name, token]) => [name, resolve(tokens, token.$value)])
          .filter(([, color]) => color.alpha === undefined || color.alpha === 1)
          .map(([name, value]) => [name, toHex(value)]),
      ),
    ]),
  );
const hex = {
  ...hexColors(),
  palettes: Object.fromEntries(palettes.map((palette) => [palette, hexColors(palette)])),
};

mkdirSync(outDir, { recursive: true });
writeFileSync(resolvePath(outDir, "theme.css"), `${css}\n`);
writeFileSync(resolvePath(outDir, "tokens.ts"), ts);
writeFileSync(
  resolvePath(outDir, "theme-colors.json"),
  `${JSON.stringify(hex, null, 2)}
`,
);
console.log(
  `tokens: ${colorNames.length} cores × ${themeNames.length} temas, ${palettes.length} paleta(s) →generated/theme.css, generated/tokens.ts, generated/theme-colors.json`,
);
