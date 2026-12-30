// O zoom do leitor de PDF: os degraus dos botões + e −, os encaixes ("largura", "página inteira") e como mostrar cada
// um. Regra pura, sem a biblioteca do PDF, para dar para provar sem navegador.

/** Os encaixes que a página recalcula quando a janela muda de tamanho. */
export type PdfFit = "auto" | "page-width" | "page-fit";

/** O zoom pedido: um encaixe ou uma escala (1 = 100%). */
export type PdfZoom = PdfFit | number;

export const PDF_MIN_SCALE = 0.25;
export const PDF_MAX_SCALE = 5;

/** Os degraus de + e −, os mesmos do leitor do Firefox. */
const STEPS = [0.25, 0.33, 0.5, 0.67, 0.75, 0.8, 0.9, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5, 3, 4, 5] as const;

/** As escalas oferecidas na lista do zoom, depois dos encaixes. */
export const PDF_ZOOM_PRESETS = [0.5, 0.75, 1, 1.25, 1.5, 2, 3, 4] as const;

export const PDF_FIT_LABELS: Record<PdfFit, string> = {
  auto: "Automático",
  "page-width": "Ajustar à largura",
  "page-fit": "Página inteira",
};

export const isPdfFit = (value: string): value is PdfFit => value in PDF_FIT_LABELS;

export const clampScale = (scale: number) => Math.min(PDF_MAX_SCALE, Math.max(PDF_MIN_SCALE, scale));

/**
 * O próximo degrau a partir da escala atual (`direction` 1 aproxima, −1 afasta). De uma escala fora dos degraus
 * (depois de uma pinça, por exemplo) vai para o degrau seguinte, nunca para o mesmo.
 */
export function stepScale(current: number, direction: 1 | -1): number {
  const epsilon = 0.001;
  if (direction > 0) return STEPS.find((step) => step > current + epsilon) ?? PDF_MAX_SCALE;
  return [...STEPS].reverse().find((step) => step < current - epsilon) ?? PDF_MIN_SCALE;
}

/** "125%": a escala como a pessoa lê. */
export const formatScale = (scale: number) => `${Math.round(scale * 100)}%`;

/** A página pedida, dentro do documento; texto que não é número fica na página atual. */
export function parsePage(input: string, current: number, total: number): number {
  const page = Number.parseInt(input.trim(), 10);
  if (!Number.isFinite(page)) return current;
  return Math.min(Math.max(page, 1), Math.max(total, 1));
}

/** A próxima volta da página, de 90 em 90 graus. */
export const nextRotation = (rotation: number, direction: 1 | -1 = 1) =>
  (((rotation + direction * 90) % 360) + 360) % 360;
