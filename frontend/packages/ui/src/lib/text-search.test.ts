import { describe, expect, it } from "vitest";
import catalog from "../test/catalog-materials.json";
import { rankByText, textSearchScore } from "./text-search";

// Nomes de materiais de um catálogo (nome e classe, da carga inicial), montados
// como os apps montam a opção do SelectBox: o nome de exibição é "nome classe" e as palavras-chave são
// o nome e a classe. Nenhum dado de cliente.
const MATERIALS = (catalog as [string, string?][]).map(([name, grade]) => ({
  label: grade ? `${name} ${grade}` : name,
  keywords: grade ? [name, grade] : [name],
}));

const search = (term: string) =>
  rankByText(MATERIALS, term, (option) => [option.label, ...option.keywords]).map(({ item }) => item.label);

describe("busca nas listas", () => {
  it('"1020" traz só os materiais com 1020, nenhum acrílico', () => {
    const found = search("1020");
    expect(found.length).toBeGreaterThan(0);
    expect(found.every((label) => label.includes("1020"))).toBe(true);
    expect(found).toContain("Aço Carbono SAE 1010/1020");
    expect(found).toContain("Aço Carbono SAE 1020 (Fundido)");
    expect(found.some((label) => label.startsWith("Acrílico"))).toBe(false);
  });

  it("o nome que começa com o termo vem antes do que só o contém", () => {
    const found = search("acr");
    expect(found.length).toBeGreaterThan(0);
    expect(found[0]).toMatch(/^Acrílico/);
    const lastAcrylic = found.findLastIndex((label) => label.startsWith("Acrílico"));
    const firstOther = found.findIndex((label) => !label.startsWith("Acrílico"));
    if (firstOther >= 0) expect(lastAcrylic).toBeLessThan(firstOther);
  });

  it("várias palavras, sem acento nem maiúscula, todas precisam casar", () => {
    const found = search("aco carbono 1020 fundido");
    expect(found).toContain("Aço Carbono SAE 1020 (Fundido)");
    expect(found).not.toContain("Aço Carbono SAE 1010/1020");
    expect(search("pmma preto")).toEqual(["Acrílico (PMMA) PMMA Preto"]);
  });

  it("palavra inteira vale mais que pedaço de palavra", () => {
    const whole = textSearchScore("1020", ["Aço Carbono SAE 1020"]);
    const piece = textSearchScore("1020", ["Liga 10200"]);
    const starts = textSearchScore("aço", ["Aço Carbono SAE 1020"]);
    const keyword = textSearchScore("chapa", ["Aço Carbono SAE 1020", "chapa"]);
    expect(starts).toBeGreaterThan(whole);
    expect(whole).toBeGreaterThan(keyword);
    expect(keyword).toBeGreaterThan(piece);
    expect(piece).toBeGreaterThan(0);
  });

  it("nunca acha pelo que não está nos textos, e busca vazia mostra tudo", () => {
    expect(textSearchScore("1020", ["Acrílico (PMMA) PMMA Preto", "Acrílico (PMMA)"])).toBe(0);
    expect(textSearchScore("   ", ["Qualquer"])).toBe(1);
  });
});
