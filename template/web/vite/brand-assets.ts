// Tudo o que carrega a marca fora do React sai daqui, montado a partir de `src/lib/brand.ts` (nome,
// descrição, símbolo) e das cores dos tokens: o título e a descrição da página, as cores da barra
// do navegador, o manifesto do PWA e o ícone. Nenhum desses tem valor escrito à mão, então trocar
// a marca ou a paleta não deixa nada para trás.
import type { Palette } from "@foundation/tokens";
import type { HtmlTagDescriptor, Plugin } from "vite";
import { iconPath, SOFT_STROKE_OPACITY, type Brand, type PaletteMark } from "../src/lib/brand.ts";

/** As cores de um tema em hexadecimal (o que `@foundation/tokens/theme-colors.json` traz). */
type ThemeHex = Record<string, string>;
type ModeColors = { light: ThemeHex; dark: ThemeHex };
export type ThemeColors = ModeColors & { palettes?: Record<string, ModeColors> };

const MANIFEST_PATH = "/manifest.webmanifest";
const ICON_PATH = iconPath("default");

/** O lado do ícone e quanto dele o símbolo ocupa (o resto é margem). */
const ICON_SIZE = 64;
const ICON_MARK_RATIO = 0.82;

function color(theme: ThemeHex, name: string): string {
  const value = theme[name];
  if (!value) {
    throw new Error(`A cor "${name}" não existe nos tokens (ou é translúcida). Rode \`pnpm gen:tokens\`.`);
  }
  return value;
}

/** O ícone do app: o símbolo da marca sobre um quadrado arredondado na cor primária. */
export function renderIcon(brand: Brand, colors: ThemeColors): string {
  const { size, strokeWidth, strokes } = brand.mark;
  const scale = Number(((ICON_SIZE * ICON_MARK_RATIO) / size).toFixed(3));
  const offset = Number(((ICON_SIZE - size * scale) / 2).toFixed(3));
  const paths = strokes
    .map(
      (stroke) => `<path d="${stroke.d}"${stroke.soft ? ` stroke-opacity="${SOFT_STROKE_OPACITY}"` : ""}/>`,
    )
    .join("");

  return [
    `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${ICON_SIZE} ${ICON_SIZE}">`,
    `<rect width="${ICON_SIZE}" height="${ICON_SIZE}" rx="14" fill="${color(colors.light, "primary")}"/>`,
    `<g transform="translate(${offset} ${offset}) scale(${scale})" fill="none" stroke="${color(colors.light, "primary-foreground")}" stroke-width="${strokeWidth}" stroke-linecap="round">${paths}</g>`,
    "</svg>",
    "",
  ].join("\n");
}

/**
 * O ícone da aba de uma paleta: o símbolo dela, sem fundo, na cor de destaque da barra lateral do
 * tema claro (o laranja oficial, na Foundation).
 */
export function renderPaletteIcon(mark: PaletteMark, colors: ModeColors): string {
  const { ring } = mark;
  const fill = color(colors.light, "sidebar-primary");

  return [
    `<svg xmlns="http://www.w3.org/2000/svg" viewBox="${mark.viewBox}">`,
    `<circle cx="${ring.cx}" cy="${ring.cy}" r="${ring.r}" fill="none" stroke="${fill}" stroke-width="${ring.strokeWidth}"/>`,
    `<path d="${mark.d}" fill="${fill}" fill-rule="evenodd"/>`,
    "</svg>",
    "",
  ].join("\n");
}

/** O manifesto do PWA: é o que o celular usa ao "instalar" o app na tela inicial. */
export function renderManifest(brand: Brand, colors: ThemeColors): string {
  const manifest = {
    name: brand.name,
    short_name: brand.shortName,
    description: brand.description,
    lang: "pt-BR",
    start_url: "/",
    display: "standalone",
    background_color: color(colors.light, "background"),
    theme_color: color(colors.light, "primary"),
    icons: [{ src: ICON_PATH, sizes: "any", type: "image/svg+xml" }],
  };

  return `${JSON.stringify(manifest, null, 2)}\n`;
}

/** As tags do `<head>` que dependem da marca. */
export function brandHeadTags(brand: Brand, colors: ThemeColors): HtmlTagDescriptor[] {
  const meta = (attrs: Record<string, string>): HtmlTagDescriptor => ({
    tag: "meta",
    attrs,
    injectTo: "head",
  });
  const link = (attrs: Record<string, string>): HtmlTagDescriptor => ({
    tag: "link",
    attrs,
    injectTo: "head",
  });

  return [
    { tag: "title", children: brand.name, injectTo: "head" },
    meta({ name: "description", content: brand.description }),
    meta({ name: "application-name", content: brand.name }),
    // A barra do navegador no celular acompanha o fundo do app em cada tema.
    meta({
      name: "theme-color",
      content: color(colors.light, "background"),
      media: "(prefers-color-scheme: light)",
    }),
    meta({
      name: "theme-color",
      content: color(colors.dark, "background"),
      media: "(prefers-color-scheme: dark)",
    }),
    link({ rel: "manifest", href: MANIFEST_PATH }),
    link({ rel: "icon", href: ICON_PATH, type: "image/svg+xml" }),
  ];
}

/**
 * Põe a marca no `index.html` e publica o manifesto e os ícones (o do produto e o de cada paleta com
 * símbolo próprio): gerados no build e servidos na hora em desenvolvimento.
 */
export function brandAssets(
  brand: Brand,
  colors: ThemeColors,
  paletteMarks: Partial<Record<Palette, PaletteMark>> = {},
): Plugin {
  const files: Record<string, { type: string; render: () => string }> = {
    [MANIFEST_PATH]: { type: "application/manifest+json", render: () => renderManifest(brand, colors) },
    [ICON_PATH]: { type: "image/svg+xml", render: () => renderIcon(brand, colors) },
  };
  for (const [palette, mark] of Object.entries(paletteMarks) as [Palette, PaletteMark][]) {
    const paletteColors = colors.palettes?.[palette];
    if (!paletteColors) {
      throw new Error(
        `A paleta "${palette}" tem símbolo, mas não está nos tokens. Rode \`pnpm gen:tokens\`.`,
      );
    }
    files[iconPath(palette)] = {
      type: "image/svg+xml",
      render: () => renderPaletteIcon(mark, paletteColors),
    };
  }

  return {
    name: "foundation:brand-assets",
    transformIndexHtml: () => brandHeadTags(brand, colors),
    configureServer(server) {
      server.middlewares.use((request, response, next) => {
        const file = files[request.url?.split("?")[0] ?? ""];
        if (!file) {
          next();
          return;
        }
        response.setHeader("Content-Type", `${file.type}; charset=utf-8`);
        response.end(file.render());
      });
    },
    generateBundle() {
      for (const [path, file] of Object.entries(files)) {
        this.emitFile({ type: "asset", fileName: path.slice(1), source: file.render() });
      }
    },
  };
}
