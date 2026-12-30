import { fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { useColumnWidth } from "@foundation/ui/hooks/use-column-width";
import { ColumnResizeHandle } from "./column-resize-handle";

const KEY = "test.column";

function Harness({ edge }: { edge?: "start" | "end" }) {
  const column = useColumnWidth({ storageKey: KEY, defaultWidth: 300, min: 200, max: 500 });
  return (
    <div style={{ width: column.width }} className="relative">
      <ColumnResizeHandle column={column} label="Largura da lista" edge={edge} />
    </div>
  );
}

const handle = () => screen.getByRole("separator", { name: "Largura da lista" });

describe("ColumnResizeHandle", () => {
  afterEach(() => window.localStorage.clear());

  it("é um separador com a largura atual, os limites e ajuste pelo teclado", () => {
    render(<Harness />);
    expect(handle()).toHaveAttribute("aria-valuenow", "300");
    expect(handle()).toHaveAttribute("aria-valuemin", "200");
    expect(handle()).toHaveAttribute("aria-valuemax", "500");

    fireEvent.keyDown(handle(), { key: "ArrowRight" });
    expect(handle()).toHaveAttribute("aria-valuenow", "316");
    fireEvent.keyDown(handle(), { key: "ArrowLeft", shiftKey: true });
    expect(handle()).toHaveAttribute("aria-valuenow", "252");
    fireEvent.keyDown(handle(), { key: "End" });
    expect(handle()).toHaveAttribute("aria-valuenow", "500");
    fireEvent.keyDown(handle(), { key: "Home" });
    expect(handle()).toHaveAttribute("aria-valuenow", "200");
  });

  it("na borda esquerda, arrastar para a esquerda alarga, sem passar do máximo", () => {
    render(<Harness edge="start" />);
    fireEvent.keyDown(handle(), { key: "ArrowLeft" });
    expect(handle()).toHaveAttribute("aria-valuenow", "316");
    fireEvent.keyDown(handle(), { key: "End" });
    fireEvent.keyDown(handle(), { key: "ArrowLeft" });
    expect(handle()).toHaveAttribute("aria-valuenow", "500");
  });

  it("lembra a largura neste navegador e o duplo clique volta à de fábrica", () => {
    const { unmount } = render(<Harness />);
    fireEvent.keyDown(handle(), { key: "ArrowRight", shiftKey: true });
    expect(window.localStorage.getItem(KEY)).toBe("364");
    unmount();

    render(<Harness />);
    expect(handle()).toHaveAttribute("aria-valuenow", "364");
    fireEvent.doubleClick(handle());
    expect(handle()).toHaveAttribute("aria-valuenow", "300");
    expect(window.localStorage.getItem(KEY)).toBeNull();
  });

  it("ignora largura guardada fora dos limites", () => {
    window.localStorage.setItem(KEY, "9999");
    render(<Harness />);
    expect(handle()).toHaveAttribute("aria-valuenow", "500");
  });
});
