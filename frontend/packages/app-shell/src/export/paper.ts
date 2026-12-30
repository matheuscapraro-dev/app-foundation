// As cores dos arquivos baixados. Excel e papel não leem os tokens do CSS e são sempre claros, então vão
// fixas aqui, num lugar só; `brand` é o `foundation-ink.900` dos tokens. Sem "#", como o Excel quer.
export const PAPER = {
  brand: "1F2C3D",
  onBrand: "FFFFFF",
  text: "1A1F2B",
  muted: "5B6475",
  line: "DDE2EA",
  soft: "EEF1F6",
  link: "1D4ED8",
} as const;
