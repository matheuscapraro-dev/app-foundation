import { describe, expect, it } from "vitest";
import { fromViewQuery, toViewQuery } from "./view-query";

const loose = { parse: (raw: unknown) => raw as Record<string, unknown> };

describe("o texto de uma visão salva", () => {
  it("vai e volta com texto, lista, número e sim/não", () => {
    const filters = { q: "chapa & tubo", status: ["Open", "Late"], days: 7, late: true };

    expect(fromViewQuery(toViewQuery(filters), loose)).toEqual(filters);
  });

  it("o que está vazio fica de fora", () => {
    expect(toViewQuery({ q: "", status: [], sort: undefined, owner: null })).toBe("");
  });

  it("valor que não é JSON (visão antiga) volta como texto", () => {
    expect(fromViewQuery("q=chapa", loose)).toEqual({ q: "chapa" });
  });

  it("quem decide o que vale é o schema da tela", () => {
    const schema = { parse: (raw: unknown) => ({ q: (raw as { q?: string }).q }) };

    expect(fromViewQuery(toViewQuery({ q: "chapa", velho: 1 }), schema)).toEqual({ q: "chapa" });
  });
});
