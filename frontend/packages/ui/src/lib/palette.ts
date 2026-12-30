// A paleta de cores que a pessoa escolhe (etapas, etiquetas). Os nomes são os mesmos que a API
// guarda; os tons vêm dos tokens `tag-<cor>` (claro e escuro). As classes ficam escritas por
// inteiro porque o Tailwind só gera o que encontra no código.

export const PALETTE_COLORS = [
  "Gray",
  "Red",
  "Orange",
  "Amber",
  "Green",
  "Teal",
  "Sky",
  "Blue",
  "Violet",
  "Pink",
] as const;

export type PaletteColorName = (typeof PALETTE_COLORS)[number];

/** O nome de cada cor para a pessoa (leitor de tela, dica do seletor). */
export const PALETTE_LABELS: Record<PaletteColorName, string> = {
  Gray: "Cinza",
  Red: "Vermelho",
  Orange: "Laranja",
  Amber: "Âmbar",
  Green: "Verde",
  Teal: "Verde-água",
  Sky: "Céu",
  Blue: "Azul",
  Violet: "Violeta",
  Pink: "Rosa",
};

type PaletteClasses = {
  /** Fundo da cor cheia: bolinha, faixa do topo da coluna. */
  solid: string;
  /** Borda da cor cheia. */
  border: string;
  /** Pílula: fundo suave e texto forte da mesma cor, legível nos dois temas. */
  soft: string;
};

export const PALETTE_CLASSES: Record<PaletteColorName, PaletteClasses> = {
  Gray: { solid: "bg-tag-gray", border: "border-tag-gray", soft: "bg-tag-gray-soft text-tag-gray-strong" },
  Red: { solid: "bg-tag-red", border: "border-tag-red", soft: "bg-tag-red-soft text-tag-red-strong" },
  Orange: {
    solid: "bg-tag-orange",
    border: "border-tag-orange",
    soft: "bg-tag-orange-soft text-tag-orange-strong",
  },
  Amber: {
    solid: "bg-tag-amber",
    border: "border-tag-amber",
    soft: "bg-tag-amber-soft text-tag-amber-strong",
  },
  Green: {
    solid: "bg-tag-green",
    border: "border-tag-green",
    soft: "bg-tag-green-soft text-tag-green-strong",
  },
  Teal: { solid: "bg-tag-teal", border: "border-tag-teal", soft: "bg-tag-teal-soft text-tag-teal-strong" },
  Sky: { solid: "bg-tag-sky", border: "border-tag-sky", soft: "bg-tag-sky-soft text-tag-sky-strong" },
  Blue: { solid: "bg-tag-blue", border: "border-tag-blue", soft: "bg-tag-blue-soft text-tag-blue-strong" },
  Violet: {
    solid: "bg-tag-violet",
    border: "border-tag-violet",
    soft: "bg-tag-violet-soft text-tag-violet-strong",
  },
  Pink: { solid: "bg-tag-pink", border: "border-tag-pink", soft: "bg-tag-pink-soft text-tag-pink-strong" },
};

/** As classes de uma cor; um nome desconhecido (API mais nova que a tela) cai no cinza. */
export function paletteClasses(color: string): PaletteClasses {
  return PALETTE_CLASSES[color as PaletteColorName] ?? PALETTE_CLASSES.Gray;
}

export function paletteLabel(color: string): string {
  return PALETTE_LABELS[color as PaletteColorName] ?? PALETTE_LABELS.Gray;
}
