import { describe, expect, it } from "vitest";
import type { GanttBar, GanttRow } from "@foundation/ui/lib/gantt-types";
import {
  assignLanes,
  clusterMilestones,
  fitLabel,
  placeLabel,
  rowHeight,
} from "@foundation/ui/lib/gantt-layout";
import { firstBarId, indexBars, neighborBarId } from "@foundation/ui/lib/gantt-nav";

const bar = (id: string, start: string, end: string): GanttBar => ({
  id,
  start,
  end,
  description: id,
  color: "Blue",
});

describe("faixas", () => {
  it("deixa operações em sequência na mesma faixa", () => {
    const { items, lanes } = assignLanes([
      bar("a", "2026-11-16", "2026-11-20"),
      bar("b", "2026-11-23", "2026-11-25"),
    ]);
    expect(lanes).toBe(1);
    expect(items.map((i) => i.lane)).toEqual([0, 0]);
  });

  it("abre outra faixa quando duas se sobrepõem, inclusive no mesmo dia", () => {
    const { items, lanes } = assignLanes([
      bar("a", "2026-11-16", "2026-11-20"),
      bar("b", "2026-11-20", "2026-11-24"),
      bar("c", "2026-11-25", "2026-11-26"),
    ]);
    expect(lanes).toBe(2);
    expect(Object.fromEntries(items.map((i) => [i.bar.id, i.lane]))).toEqual({ a: 0, b: 1, c: 0 });
  });

  it("usa as datas da prévia no lugar das originais", () => {
    const { lanes } = assignLanes(
      [bar("a", "2026-11-16", "2026-11-20"), bar("b", "2026-11-23", "2026-11-25")],
      { a: { start: "2026-11-18", end: "2026-11-24" } },
    );
    expect(lanes).toBe(2);
  });

  it("cresce a linha por faixa", () => {
    expect(rowHeight("comfortable", 1)).toBe(40);
    expect(rowHeight("comfortable", 2)).toBe(66);
    expect(rowHeight("compact", 1)).toBe(28);
  });
});

describe("marcos", () => {
  it("junta o mesmo dia e mostra o estado mais urgente", () => {
    const clusters = clusterMilestones([
      { id: "1", date: "2026-11-20", label: "Coletar", state: "done" },
      { id: "2", date: "2026-11-20", label: "Inspecionar", state: "overdue" },
      { id: "3", date: "2026-11-18", label: "Verificar" },
    ]);
    expect(clusters.map((c) => [c.date, c.items.length, c.state])).toEqual([
      ["2026-11-18", 1, "pending"],
      ["2026-11-20", 2, "overdue"],
    ]);
  });
});

describe("rótulo", () => {
  it("vai dentro se cabe, depois se há espaço, senão só na dica", () => {
    expect(placeLabel("Usinagem", 120, 0, false)).toBe("inside");
    expect(placeLabel("Usinagem", 40, 200, false)).toBe("after");
    expect(placeLabel("Usinagem", 40, 10, false)).toBe("none");
    expect(placeLabel(undefined, 400, 400, false)).toBe("none");
  });

  it("mostra texto sempre que der: completo dentro, completo depois, senão o curto dentro", () => {
    const full = "Usinagem CNC · Tornopar";
    expect(fitLabel(full, "Usinagem CNC", 220, 0, false)).toEqual({ text: full, placement: "inside" });
    expect(fitLabel(full, "Usinagem CNC", 60, 300, false)).toEqual({ text: full, placement: "after" });
    expect(fitLabel(full, "Usinagem CNC", 60, 10, false)).toEqual({
      text: "Usinagem CNC",
      placement: "inside",
    });
    expect(fitLabel(full, undefined, 60, 10, false)).toEqual({ text: full, placement: "inside" });
    expect(fitLabel(full, "Usinagem CNC", 30, 10, false)).toBeNull();
    expect(fitLabel(undefined, undefined, 400, 400, false)).toBeNull();
  });
});

describe("teclado", () => {
  const rows: GanttRow[] = [
    {
      id: "r1",
      label: "A",
      textLabel: "A",
      bars: [bar("b", "2026-11-23", "2026-11-25"), bar("a", "2026-11-16", "2026-11-20")],
    },
    { id: "r2", label: "G", textLabel: "G" },
    {
      id: "r3",
      label: "C",
      textLabel: "C",
      bars: [bar("c", "2026-11-10", "2026-11-12"), bar("d", "2026-11-24", "2026-11-26")],
    },
  ];
  const at = indexBars(rows);

  it("entra pela primeira barra e anda na linha pela ordem das datas", () => {
    expect(firstBarId(rows)).toBe("a");
    expect(neighborBarId(rows, at.get("a")!, "right")).toBe("b");
    expect(neighborBarId(rows, at.get("a")!, "left")).toBeNull();
  });

  it("desce para a barra mais próxima, pulando linhas sem barras", () => {
    expect(neighborBarId(rows, at.get("b")!, "down")).toBe("d");
    expect(neighborBarId(rows, at.get("c")!, "up")).toBe("a");
  });
});
