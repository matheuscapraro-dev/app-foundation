// A escala dos gráficos de barras: sem React, para ser provada sozinha.

/**
 * As marcas do eixo: de zero até um teto redondo (1, 2, 2,5 ou 5 vezes uma potência de dez) que
 * cobre o maior valor, em quatro passos ou menos. Com `integers`, o passo nunca é menor que 1 nem
 * quebrado (quantidades: não existe meia conversa).
 */
export function niceTicks(
  max: number,
  { steps = 4, integers = false }: { steps?: number; integers?: boolean } = {},
): number[] {
  if (max <= 0) return [0, 1];
  const rough = integers ? Math.max(1, max / steps) : max / steps;
  const magnitude = 10 ** Math.floor(Math.log10(rough));
  const step =
    (integers ? [1, 2, 5, 10] : [1, 2, 2.5, 5, 10])
      .map((factor) => factor * magnitude)
      .find((candidate) => candidate >= rough) ?? rough;
  const count = Math.ceil(max / step);
  return Array.from({ length: count + 1 }, (_, index) => Number((index * step).toPrecision(12)));
}
