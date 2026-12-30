/** O texto das medidas do visualizador 3D: milímetros, áreas e ângulos em pt-BR, nos eixos do arquivo. */
import type { Vec3 } from "@foundation/ui/lib/model-scene-data";

export const mmFormat = new Intl.NumberFormat("pt-BR", {
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
});
const areaFormat = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 1 });
const angleFormat = new Intl.NumberFormat("pt-BR", { minimumFractionDigits: 1, maximumFractionDigits: 1 });

export function formatMm(value: number): string {
  return `${mmFormat.format(Math.abs(value) < 0.005 ? 0 : value)} mm`;
}

export function formatArea(value: number): string {
  return `${areaFormat.format(value)} mm²`;
}

export function formatAngle(degrees: number): string {
  return `${angleFormat.format(degrees)}°`;
}

/** Do glTF (Y para cima) de volta ao sistema do arquivo (Z para cima), que é o que a pessoa conhece. */
export function toFileAxes([x, y, z]: Vec3): Vec3 {
  return [x, -z, y];
}

export function formatPoint(point: Vec3): string {
  const [x, y, z] = toFileAxes(point);
  return `X ${mmFormat.format(x)} · Y ${mmFormat.format(y)} · Z ${mmFormat.format(z)}`;
}

/** As medidas gerais da peça (X × Y × Z do arquivo), para o resumo fixo do visualizador. */
export function formatSize(size: Vec3): string {
  return `${size.map((value) => mmFormat.format(value)).join(" × ")} mm`;
}
