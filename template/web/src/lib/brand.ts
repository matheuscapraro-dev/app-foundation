// A marca do produto num lugar só: o nome, a frase que o descreve e o desenho do símbolo. O app
// (logo, textos) e o build (título da página, manifesto do PWA, ícone) leem daqui. As cores, as
// fontes, os cantos e as sombras da marca não moram aqui: são tokens (`packages/tokens`).
//
// Para trocar a identidade visual, veja "Identidade visual" em docs/arquitetura.md.

import type { Palette } from "@foundation/tokens";

export type BrandStroke = {
  /** O traço, em comandos de caminho SVG, na grade do símbolo. */
  d: string;
  /** Traço de apoio, desenhado mais claro. */
  soft?: boolean;
};

export type Brand = {
  name: string;
  /** Nome curto, para o ícone na tela inicial do celular (até uns 12 caracteres). */
  shortName: string;
  /** O que o produto é, em uma frase: vai para buscadores e para o instalador do PWA. */
  description: string;
  /** O símbolo, desenhado em traços arredondados numa grade quadrada. */
  mark: {
    /** O lado da grade. */
    size: number;
    strokeWidth: number;
    strokes: readonly BrandStroke[];
  };
};

export const brand: Brand = {
  name: "TemplateApp",
  shortName: "TemplateApp",
  description: "Descrição do app de modelo.",
  // Um símbolo provisório (um quadrado com um traço): troque pelo desenho do produto.
  mark: {
    size: 24,
    strokeWidth: 2.4,
    strokes: [
      { d: "M6 5h12a1 1 0 0 1 1 1v12a1 1 0 0 1-1 1H6a1 1 0 0 1-1-1V6a1 1 0 0 1 1-1Z" },
      { d: "M9 12h6", soft: true },
    ],
  },
};

/** A opacidade do traço de apoio do símbolo, igual no app e no ícone. */
export const SOFT_STROKE_OPACITY = 0.6;

/**
 * O símbolo de uma paleta de cliente, que entra no lugar do símbolo do produto quando ela está
 * escolhida. Desenho em formas preenchidas (regra `evenodd`) dentro de um anel.
 */
export type PaletteMark = {
  viewBox: string;
  ring: { cx: number; cy: number; r: number; strokeWidth: number };
  /** As formas, em comandos de caminho SVG. */
  d: string;
};

/** O símbolo da paleta Foundation: três blocos empilhados. Troque pelo desenho da sua marca. */
export const foundationMark: PaletteMark = {
  viewBox: "0 0 100 100",
  ring: { cx: 50, cy: 50, r: 46, strokeWidth: 4 },
  d: ["M28 60h20v16H28Z", "M52 60h20v16H52Z", "M40 40h20v16H40Z", "M46 24h8v12h-8Z"].join(""),
};

/** O ícone da aba para cada paleta: gerado no build (`vite/brand-assets.ts`). */
export function iconPath(palette: Palette): string {
  return palette === "default" ? "/icon.svg" : `/icon-${palette}.svg`;
}
