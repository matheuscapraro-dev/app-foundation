import { describe, expect, it } from "vitest";
import {
  addDays,
  createGanttScale,
  diffDays,
  isWeekday,
  monthLabel,
  shortDateLabel,
  stepWorkday,
} from "@foundation/ui/lib/gantt-scale";

describe("datas", () => {
  it("soma e subtrai dias atravessando mês e horário de verão", () => {
    expect(addDays("2026-10-31", 1)).toBe("2026-11-01");
    expect(addDays("2026-03-01", -1)).toBe("2026-02-28");
    expect(diffDays("2026-11-18", "2026-11-25")).toBe(7);
  });

  it("acha o próximo dia útil pulando fim de semana e feriado", () => {
    const holidays = new Set(["2026-11-20"]);
    const isWorkday = (iso: string) => isWeekday(iso) && !holidays.has(iso);
    expect(stepWorkday("2026-11-19", 1, isWorkday)).toBe("2026-11-23");
    expect(stepWorkday("2026-11-23", -1, isWorkday)).toBe("2026-11-19");
  });

  it("escreve mês e dia curtos", () => {
    expect(monthLabel("2026-11-18")).toBe("nov");
    expect(shortDateLabel("2026-11-18")).toBe("18/11");
  });
});

describe("escala", () => {
  it("põe cada dia útil com a largura do zoom e o fim do dia no começo do seguinte", () => {
    const scale = createGanttScale({ from: "2026-11-16", to: "2026-11-22", zoom: "day" });
    expect(scale.width).toBe(7 * 40);
    expect(scale.x("2026-11-16")).toBe(0);
    expect(scale.xEnd("2026-11-16")).toBe(40);
    expect(scale.days.filter((d) => !d.workday).map((d) => d.iso)).toEqual(["2026-11-21", "2026-11-22"]);
  });

  it("comprime os dias não úteis quando pedido", () => {
    const scale = createGanttScale({
      from: "2026-11-16",
      to: "2026-11-22",
      zoom: "day",
      compressNonWorkdays: true,
    });
    expect(scale.width).toBeCloseTo(5 * 40 + 2 * 14);
    expect(scale.x("2026-11-23")).toBeCloseTo(scale.width);
  });

  it("volta do pixel para o dia, dentro e fora do intervalo", () => {
    const scale = createGanttScale({ from: "2026-11-16", to: "2026-11-30", zoom: "week" });
    expect(scale.dateAt(0)).toBe("2026-11-16");
    expect(scale.dateAt(16 * 3 + 5)).toBe("2026-11-19");
    expect(scale.dateAt(-1)).toBe("2026-11-15");
    expect(scale.dateAt(scale.width + 16)).toBe("2026-12-02");
    expect(scale.x("2026-12-02")).toBe(scale.width + 16);
  });

  it("marca começo de mês e segundas", () => {
    const scale = createGanttScale({ from: "2026-11-29", to: "2026-12-02", zoom: "month" });
    expect(scale.days.find((d) => d.monthStart)?.iso).toBe("2026-12-01");
    expect(scale.days.find((d) => d.weekStart)?.iso).toBe("2026-11-30");
  });
});
