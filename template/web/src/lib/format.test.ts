import { describe, expect, it } from "vitest";
import { firstName, formatDate, formatNumber, formatPhone, formatShortDate, initials } from "./format";

describe("formatPhone", () => {
  it.each([
    ["+5511912345678", "+55 (11) 91234-5678"],
    ["5511912345678", "+55 (11) 91234-5678"],
    ["11912345678", "(11) 91234-5678"],
    ["1132345678", "(11) 3234-5678"],
  ])("formata %s como %s", (input, expected) => {
    expect(formatPhone(input)).toBe(expected);
  });

  it("devolve como está o que não reconhece como telefone brasileiro", () => {
    expect(formatPhone("+14155552671234")).toBe("+14155552671234");
    expect(formatPhone("12345678")).toBe("12345678");
  });

  it("trata ausência de telefone", () => {
    expect(formatPhone(null)).toBe("");
    expect(formatPhone(undefined)).toBe("");
    expect(formatPhone("")).toBe("");
  });
});

describe("initials", () => {
  it.each([
    ["Ana Maria Souza", "AS"],
    ["ana", "A"],
    ["  João   Lima ", "JL"],
    ["Álvaro Dias", "ÁD"],
    ["", "#"],
    ["+55 11 98765-4321", "#"],
  ])("%s → %s", (name, expected) => {
    expect(initials(name)).toBe(expected);
  });
});

describe("demais formatadores", () => {
  it("usa o padrão brasileiro para datas e números", () => {
    expect(formatDate("2026-10-03T12:00:00Z")).toBe("3 de out. de 2026");
    expect(formatShortDate("2026-10-03T12:00:00Z", new Date("2026-12-01T12:00:00Z"))).toBe("3 de out.");
    expect(formatShortDate("2025-10-03T12:00:00Z", new Date("2026-12-01T12:00:00Z"))).toBe(
      "3 de out. de 2025",
    );
    expect(formatNumber(1234567)).toBe("1.234.567");
  });

  it("pega o primeiro nome", () => {
    expect(firstName("  Ana Souza ")).toBe("Ana");
    expect(firstName("Ana")).toBe("Ana");
  });
});
