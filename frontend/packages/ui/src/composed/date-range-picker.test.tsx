import { fireEvent, render, screen } from "@testing-library/react";
import { beforeAll, describe, expect, it, vi } from "vitest";
import { formatIsoRange } from "@foundation/ui/lib/date-display";
import { pastRangePresets } from "@foundation/ui/lib/date-presets";
import { DateRangePicker } from "./date-range-picker";

describe("período por extenso", () => {
  it("não repete o ano e diz quando uma ponta está aberta", () => {
    expect(formatIsoRange("2026-10-15", "2026-10-22")).toBe("15 de out. – 22 de out. de 2026");
    expect(formatIsoRange("2025-12-20", "2026-01-05")).toBe("20 de dez. de 2025 – 5 de jan. de 2026");
    expect(formatIsoRange("2026-10-15", "2026-10-15")).toBe("15 de out. de 2026");
    expect(formatIsoRange("2026-10-15", undefined)).toBe("a partir de 15 de out. de 2026");
    expect(formatIsoRange(undefined, "2026-10-22")).toBe("até 22 de out. de 2026");
    expect(formatIsoRange(undefined, undefined)).toBe("");
  });

  it("atalhos terminam hoje e o mês passado fecha no último dia", () => {
    const presets = pastRangePresets(new Date(2026, 2, 10));
    expect(presets.find((preset) => preset.label === "Últimos 7 dias")).toEqual({
      label: "Últimos 7 dias",
      from: "2026-03-04",
      to: "2026-03-10",
    });
    expect(presets.find((preset) => preset.label === "Mês passado")).toMatchObject({
      from: "2026-02-01",
      to: "2026-02-28",
    });
  });
});

describe("DateRangePicker", () => {
  beforeAll(async () => {
    await import("@foundation/ui/components/calendar");
  }, 60_000);

  it("marca o começo e o fim em dois cliques", async () => {
    const onChange = vi.fn();
    render(
      <DateRangePicker
        aria-label="Criado entre"
        value={{ from: "2026-10-01", to: "2026-10-03" }}
        onChange={onChange}
      />,
    );

    fireEvent.click(screen.getByRole("button", { name: /Criado entre/ }));
    fireEvent.click(await screen.findByRole("button", { name: /(^|\s)10 de outubro de 2026/i }));
    expect(onChange).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: /(^|\s)20 de outubro de 2026/i }));
    expect(onChange).toHaveBeenLastCalledWith({ from: "2026-10-10", to: "2026-10-20" });
  });

  it("escolhe pelo atalho e apaga quando pode", async () => {
    const onChange = vi.fn();
    render(
      <DateRangePicker
        aria-label="Período"
        clearable
        value={{ from: "2026-10-01" }}
        presets={[{ label: "Outubro", from: "2026-10-01", to: "2026-10-31" }]}
        onChange={onChange}
      />,
    );

    fireEvent.click(screen.getByRole("button", { name: /^Período:/ }));
    fireEvent.click(await screen.findByRole("button", { name: "Outubro" }));
    expect(onChange).toHaveBeenLastCalledWith({ from: "2026-10-01", to: "2026-10-31" });

    fireEvent.click(screen.getByRole("button", { name: "Limpar período" }));
    expect(onChange).toHaveBeenLastCalledWith({});
  });
});
