import { expect, it } from "vitest";
import { inPeriod, periodText } from "./run";

const column = { header: "Dia", value: (row: string | null) => row, kind: "date" as const };

it("o período inclui as duas pontas e deixa de fora o que não tem data", () => {
  const december = inPeriod({ column, from: "2026-12-01", to: "2026-12-31" });
  const list = ["2026-11-30", "2026-12-01", "2026-12-31T23:59:00", "2027-01-01", null];
  expect(list.filter(december)).toEqual(["2026-12-01", "2026-12-31T23:59:00"]);
  expect(list.filter(inPeriod({ column, from: "2026-12-31" }))).toEqual([
    "2026-12-31T23:59:00",
    "2027-01-01",
  ]);
});

it("diz o período por extenso", () => {
  expect(periodText("2026-12-01", "2026-12-31")).toBe("de 01/12/2026 a 31/12/2026");
  expect(periodText("2026-12-01", "2026-12-01")).toBe("01/12/2026");
  expect(periodText("2026-12-01", undefined)).toBe("a partir de 01/12/2026");
  expect(periodText(undefined, "2026-12-31")).toBe("até 31/12/2026");
});
