import { describe, expect, it } from "vitest";
import { clampScale, formatScale, isPdfFit, nextRotation, parsePage, stepScale } from "./pdf-zoom";

describe("zoom do leitor de PDF", () => {
  it("anda pelos degraus e para nos limites", () => {
    expect(stepScale(1, 1)).toBe(1.1);
    expect(stepScale(1, -1)).toBe(0.9);
    expect(stepScale(5, 1)).toBe(5);
    expect(stepScale(0.25, -1)).toBe(0.25);
  });

  it("de uma escala fora dos degraus vai para o degrau seguinte", () => {
    expect(stepScale(1.03, 1)).toBe(1.1);
    expect(stepScale(1.03, -1)).toBe(1);
    expect(stepScale(0.6, -1)).toBe(0.5);
  });

  it("limita a escala e mostra em porcentagem", () => {
    expect(clampScale(9)).toBe(5);
    expect(clampScale(0.01)).toBe(0.25);
    expect(formatScale(1.254)).toBe("125%");
  });

  it("reconhece os encaixes", () => {
    expect(isPdfFit("page-width")).toBe(true);
    expect(isPdfFit("1.5")).toBe(false);
  });
});

describe("página e rotação", () => {
  it("leva a página pedida para dentro do documento", () => {
    expect(parsePage("4", 1, 10)).toBe(4);
    expect(parsePage("40", 1, 10)).toBe(10);
    expect(parsePage("0", 3, 10)).toBe(1);
    expect(parsePage("abc", 3, 10)).toBe(3);
  });

  it("gira de 90 em 90 graus nos dois sentidos", () => {
    expect(nextRotation(270)).toBe(0);
    expect(nextRotation(0, -1)).toBe(270);
  });
});
