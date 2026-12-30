import { describe, expect, it } from "vitest";
import { countdownLabel, deadlineOf, durationLabel, refreshEvery, urgencyOf } from "./countdown";

const now = new Date(2026, 10, 27, 10, 0, 0);
const hoursFromNow = (hours: number) => new Date(now.getTime() + hours * 3_600_000);

describe("countdown", () => {
  it("um dia sem hora vale até o fim dele", () => {
    const deadline = deadlineOf("2026-11-27")!;
    expect(deadline.getDate()).toBe(27);
    expect(deadline.getHours()).toBe(23);
    expect(urgencyOf(deadline, now)).toBe("critical");
    expect(countdownLabel(deadline, now)).toBe("faltam 13 h e 59 min");
  });

  it("aceita instante ISO e descarta o que não é data", () => {
    expect(deadlineOf("2026-11-27T13:00:00.000Z")?.toISOString()).toBe("2026-11-27T13:00:00.000Z");
    expect(deadlineOf("amanhã")).toBeUndefined();
  });

  it("diz quanto falta e quanto passou, no singular e no plural", () => {
    expect(countdownLabel(hoursFromNow(24 * 5), now)).toBe("faltam 5 dias");
    expect(countdownLabel(hoursFromNow(28), now)).toBe("falta 1 dia e 4 h");
    expect(countdownLabel(hoursFromNow(1), now)).toBe("falta 1 h");
    expect(countdownLabel(hoursFromNow(-3), now)).toBe("atrasado há 3 h");
    expect(durationLabel(30_000)).toBe("menos de 1 min");
  });

  it("a urgência vai de com folga a atrasado", () => {
    expect(urgencyOf(hoursFromNow(24 * 4), now)).toBe("ok");
    expect(urgencyOf(hoursFromNow(48), now)).toBe("soon");
    expect(urgencyOf(hoursFromNow(5), now)).toBe("critical");
    expect(urgencyOf(hoursFromNow(-1), now)).toBe("overdue");
  });

  it("perto do prazo atualiza a cada minuto; longe, a cada hora", () => {
    expect(refreshEvery(hoursFromNow(5), now)).toBe(60_000);
    expect(refreshEvery(hoursFromNow(24 * 10), now)).toBe(3_600_000);
  });
});
