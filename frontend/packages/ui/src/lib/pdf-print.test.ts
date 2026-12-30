import { describe, expect, it } from "vitest";
import { printScale } from "@foundation/ui/lib/pdf-print";

describe("a resolução da impressão do PDF", () => {
  it("imprime uma folha A4 a 150 dpi", () => {
    expect(printScale(595, 842)).toBeCloseTo(150 / 72);
  });

  it("baixa a resolução de uma prancha grande para caber na memória", () => {
    const scale = printScale(2384, 3370);
    expect(scale).toBeLessThan(150 / 72);
    expect(2384 * 3370 * scale * scale).toBeCloseTo(16_000_000, -3);
  });
});
