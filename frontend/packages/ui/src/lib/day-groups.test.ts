import { describe, expect, it } from "vitest";
import { groupByDay } from "./day-groups";

const now = new Date(2026, 9, 18, 15, 0);
const at = (days: number, hours = 10) => new Date(2026, 9, 18 - days, hours).toISOString();

describe("grupos por dia", () => {
  it("separa hoje, ontem, esta semana, este mês e os meses anteriores, na ordem da lista", () => {
    const items = [
      at(0, 14),
      at(0, 9),
      at(1),
      at(3),
      at(10),
      new Date(2026, 8, 5).toISOString(),
      new Date(2025, 11, 20).toISOString(),
    ];

    const groups = groupByDay(items, (item) => item, now);

    expect(groups.map((group) => [group.label, group.items.length])).toEqual([
      ["Hoje", 2],
      ["Ontem", 1],
      ["Esta semana", 1],
      ["Este mês", 1],
      ["Setembro de 2026", 1],
      ["Dezembro de 2025", 1],
    ]);
  });

  it("lista vazia não tem grupo", () => {
    expect(groupByDay([], (item: string) => item, now)).toEqual([]);
  });
});
