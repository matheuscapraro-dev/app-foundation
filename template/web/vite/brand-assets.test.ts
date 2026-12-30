import { describe, expect, it } from "vitest";
import type { Brand, PaletteMark } from "../src/lib/brand.ts";
import {
  brandAssets,
  brandHeadTags,
  renderIcon,
  renderManifest,
  renderPaletteIcon,
  type ThemeColors,
} from "./brand-assets.ts";

const brand: Brand = {
  name: "Vende Mais",
  shortName: "Vende+",
  description: "Um app de exemplo.",
  mark: { size: 20, strokeWidth: 2, strokes: [{ d: "M4 16V8" }, { d: "M10 16v-4", soft: true }] },
};

const colors: ThemeColors = {
  light: { background: "#ffffff", primary: "#0a7d3c", "primary-foreground": "#f4fff8" },
  dark: { background: "#101412", primary: "#5fd08c", "primary-foreground": "#06120b" },
};

describe("marca fora do React", () => {
  it("o ícone desenha os traços da marca nas cores do tema, centralizados", () => {
    const icon = renderIcon(brand, colors);

    expect(icon).toContain('viewBox="0 0 64 64"');
    expect(icon).toContain('fill="#0a7d3c"');
    expect(icon).toContain('stroke="#f4fff8"');
    expect(icon).toContain('<path d="M4 16V8"/>');
    expect(icon).toContain('<path d="M10 16v-4" stroke-opacity="0.6"/>');
    // Grade de 20 ocupando 82% de 64: escala 2,624, com a sobra dividida entre as margens.
    expect(icon).toContain('transform="translate(5.76 5.76) scale(2.624)"');
  });

  it("o manifesto leva o nome, a descrição e as cores do tema claro", () => {
    expect(JSON.parse(renderManifest(brand, colors))).toMatchObject({
      name: "Vende Mais",
      short_name: "Vende+",
      description: "Um app de exemplo.",
      background_color: "#ffffff",
      theme_color: "#0a7d3c",
      icons: [{ src: "/icon.svg", sizes: "any", type: "image/svg+xml" }],
    });
  });

  it("o <head> ganha título, descrição e a cor da barra do navegador de cada tema", () => {
    const tags = brandHeadTags(brand, colors);
    const metas = tags.filter((tag) => tag.tag === "meta").map((tag) => tag.attrs);

    expect(tags).toContainEqual({ tag: "title", children: "Vende Mais", injectTo: "head" });
    expect(metas).toContainEqual({ name: "description", content: "Um app de exemplo." });
    expect(metas).toContainEqual({
      name: "theme-color",
      content: "#ffffff",
      media: "(prefers-color-scheme: light)",
    });
    expect(metas).toContainEqual({
      name: "theme-color",
      content: "#101412",
      media: "(prefers-color-scheme: dark)",
    });
  });

  it("acusa a cor que falta nos tokens em vez de publicar um ícone quebrado", () => {
    const incomplete: ThemeColors = { light: { background: "#ffffff" }, dark: colors.dark };

    expect(() => renderIcon(brand, incomplete)).toThrow(/"primary" não existe/);
  });

  it("o ícone de uma paleta desenha o símbolo dela na cor de destaque da barra lateral, sem fundo", () => {
    const mark: PaletteMark = {
      viewBox: "0 0 10 10",
      ring: { cx: 5, cy: 5, r: 4, strokeWidth: 1 },
      d: "M4 4h2v2H4Z",
    };
    const icon = renderPaletteIcon(mark, {
      light: { "sidebar-primary": "#1f9e8f" },
      dark: { "sidebar-primary": "#1f9e8f" },
    });

    expect(icon).toContain('viewBox="0 0 10 10"');
    expect(icon).toContain('stroke="#1f9e8f"');
    expect(icon).toContain('<path d="M4 4h2v2H4Z" fill="#1f9e8f" fill-rule="evenodd"/>');
    expect(icon).not.toContain("<rect");
  });

  it("acusa o símbolo de uma paleta que não está nos tokens", () => {
    const mark: PaletteMark = {
      viewBox: "0 0 10 10",
      ring: { cx: 5, cy: 5, r: 4, strokeWidth: 1 },
      d: "M0 0Z",
    };

    expect(() => brandAssets(brand, colors, { foundation: mark })).toThrow(/"foundation" tem símbolo/);
  });
});
