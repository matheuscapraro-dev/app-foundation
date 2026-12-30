import { describe, expect, it } from "vitest";
import { compare, comparedWith, formatDays, formatMinutes } from "./numbers";
import { bucketLabels, periodDates, periodName, periodSentence, shiftPeriod } from "./period";
import { ownersOf } from "./search";

const today = new Date(2026, 9, 16); // 16 de outubro de 2026

describe("periodDates", () => {
  it("counts the presets back from today", () => {
    expect(periodDates("30d", today)).toEqual({ from: "2026-09-17", to: "2026-10-16" });
    expect(periodDates("7d", today)).toEqual({ from: "2026-10-10", to: "2026-10-16" });
    expect(periodDates("month", today)).toEqual({ from: "2026-10-01", to: "2026-10-16" });
    expect(periodDates("lastMonth", today)).toEqual({ from: "2026-09-01", to: "2026-09-30" });
    expect(periodDates("12m", today)).toEqual({ from: "2025-11-01", to: "2026-10-16" });
    expect(periodDates("year", today)).toEqual({ from: "2026-01-01", to: "2026-10-16" });
  });

  it("falls back to 30 days when the custom range is incomplete or backwards", () => {
    expect(periodDates("custom", today, { from: "2026-05-01", to: "2026-05-31" })).toEqual({
      from: "2026-05-01",
      to: "2026-05-31",
    });
    expect(periodDates("custom", today, { from: "2026-05-31", to: "2026-05-01" })).toEqual(
      periodDates("30d", today),
    );
    expect(periodDates("custom", today, { from: "2026-05-01" })).toEqual(periodDates("30d", today));
  });

  it("knows the quarters and last year, across the turn of the year", () => {
    expect(periodDates("quarter", today)).toEqual({ from: "2026-10-01", to: "2026-10-16" });
    expect(periodDates("lastQuarter", today)).toEqual({ from: "2026-07-01", to: "2026-09-30" });
    expect(periodDates("lastQuarter", new Date(2027, 1, 3))).toEqual({
      from: "2026-10-01",
      to: "2026-12-31",
    });
    expect(periodDates("lastYear", today)).toEqual({ from: "2025-01-01", to: "2025-12-31" });
  });
});

describe("compare", () => {
  it("writes the change in percent and knows when going up is bad", () => {
    expect(compare({ current: 1180, previous: 1000 })).toEqual({
      direction: "up",
      tone: "positive",
      text: "+18% que no período anterior",
      short: "+18%",
    });
    expect(compare({ current: 12, previous: 10 }, { better: "down" })).toMatchObject({
      direction: "up",
      tone: "negative",
    });
    expect(compare({ current: 5, previous: 10 })?.text).toBe("−50% que no período anterior");
  });

  it("compares rates in percentage points", () => {
    expect(compare({ current: 0.6, previous: 0.55 }, { kind: "rate" })?.text).toBe(
      "+5 p.p. que no período anterior",
    );
  });

  it("names the period it is compared with", () => {
    const { text } = compare({ current: 1180, previous: 1000 })!;
    expect(comparedWith(text, undefined)).toBe(text);
    expect(comparedWith(text, "LastYear")).toBe("+18% que no mesmo período do ano passado");
  });

  it("has nothing to say without a base", () => {
    expect(compare({ current: null, previous: 0.5 }, { kind: "rate" })).toBeNull();
    expect(compare({ current: 300, previous: 0 })?.text).toBe("Nada no período anterior");
    expect(compare({ current: 0, previous: 0 })?.direction).toBe("flat");
  });
});

describe("labels", () => {
  it("names each point of the series", () => {
    expect(bucketLabels("2026-10-16", "Day", false)).toEqual({
      axis: "16/10",
      title: expect.stringMatching(/^Sex/),
    });
    expect(bucketLabels("2026-10-12", "Week", false).title).toBe("Semana de 12/10");
    expect(bucketLabels("2026-10-01", "Month", false)).toEqual({ axis: "out", title: "Outubro de 2026" });
  });

  it("writes days with one decimal", () => {
    expect(formatDays(12)).toBe("12 dias");
    expect(formatDays(1)).toBe("1 dia");
    expect(formatDays(0.5)).toBe("0,5 dia");
    expect(formatDays(null)).toBe("—");
  });
});

describe("formatMinutes", () => {
  it("writes the wait the short way", () => {
    expect(formatMinutes(8)).toBe("8 min");
    expect(formatMinutes(80)).toBe("1 h 20 min");
    expect(formatMinutes(120)).toBe("2 h");
    expect(formatMinutes(2 * 24 * 60)).toBe("2 dias");
  });
});

describe("shiftPeriod", () => {
  const custom = (from: string, to: string) => ({ period: "custom" as const, from, to });
  const named = (period: string | undefined) => ({ period, from: undefined, to: undefined });

  it("anda de mês em mês, de trimestre em trimestre e de ano em ano", () => {
    expect(shiftPeriod({ period: "month" }, -1, today)).toEqual(named("lastMonth"));
    expect(shiftPeriod({ period: "lastMonth" }, -1, today)).toEqual(custom("2026-08-01", "2026-08-31"));
    expect(shiftPeriod(custom("2026-08-01", "2026-08-31"), 1, today)).toEqual(named("lastMonth"));
    // Em outubro o mês e o trimestre têm as mesmas datas: fica com o do passo.
    expect(shiftPeriod({ period: "lastQuarter" }, 1, today)).toEqual(named("quarter"));
    expect(shiftPeriod({ period: "lastMonth" }, 1, today)).toEqual(named("month"));
    expect(shiftPeriod({ period: "year" }, -1, today)).toEqual(named("lastYear"));
    expect(shiftPeriod({ period: "12m" }, -1, today)).toEqual(custom("2024-11-01", "2025-10-31"));
    expect(shiftPeriod({ period: "lastMonth" }, -1, new Date(2027, 1, 3))).toEqual(
      custom("2026-12-01", "2026-12-31"),
    );
  });

  it("anda pelo número de dias nos outros, e não passa de hoje", () => {
    const before = shiftPeriod({}, -1, today)!;
    expect(before).toEqual(custom("2026-08-18", "2026-09-16"));
    expect(shiftPeriod(before, 1, today)).toEqual(named(undefined));
    expect(shiftPeriod(custom("2026-10-02", "2026-10-11"), 1, today)).toEqual(
      custom("2026-10-07", "2026-10-16"),
    );
    expect(shiftPeriod({ period: "month" }, 1, today)).toBeNull();
    expect(shiftPeriod({}, 1, today)).toBeNull();
  });

  it("dá o nome do mês às datas que fecham um", () => {
    expect(periodName("custom", "2026-08-01", "2026-08-31")).toBe("Agosto de 2026");
    expect(periodName("custom", "2026-08-01", "2026-08-30")).toBe("Personalizado");
    expect(periodName("month", "2026-10-01", "2026-10-16")).toBe("Este mês");
  });
});

describe("o recorte", () => {
  it("troca quem está vendo pelo id e separa o sem responsável", () => {
    expect(ownersOf(undefined, "eu")).toEqual({});
    expect(ownersOf(["me", "eu", "u1", "none"], "eu")).toEqual({ ownerId: ["eu", "u1"], withoutOwner: true });
  });

  it("diz o período e a comparação numa frase", () => {
    expect(periodSentence({ period: "month", compare: "lastYear" }, today)).toBe(
      "Este mês, de 01/10 a 16/10, comparado com o mesmo período do ano passado.",
    );
  });
});
