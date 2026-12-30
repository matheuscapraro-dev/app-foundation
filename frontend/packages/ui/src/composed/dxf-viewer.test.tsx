import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import type * as dxfEngine from "@foundation/ui/lib/dxf-engine";
import { dxfSize } from "@foundation/ui/lib/dxf-engine";
import { DxfViewer, type ViewerDxf } from "./dxf-viewer";

// O WebGL não roda no happy-dom: a prova cobre a janela e o que a pessoa vê quando o DXF não abre.
const load = vi.fn(() => Promise.reject(new Error("sem WebGL")));
vi.mock("@foundation/ui/lib/dxf-engine", async (original) => ({
  ...(await original<typeof dxfEngine>()),
  loadDxfEngine: () => load(),
}));

const file: ViewerDxf = {
  id: "a",
  name: "corte.dxf",
  src: "/corte.dxf",
  downloadHref: "/corte.dxf?download=true",
};

describe("DxfViewer", () => {
  it("mostra o nome e, quando o desenho não abre, oferece tentar de novo e baixar", async () => {
    render(<DxfViewer file={file} open onOpenChange={() => {}} />);

    expect(screen.getByRole("dialog", { name: "corte.dxf" })).toBeInTheDocument();
    expect(await screen.findByText("O DXF não abriu")).toBeInTheDocument();
    expect(screen.getAllByRole("link", { name: /Baixar/ })[0]).toHaveAttribute(
      "href",
      "/corte.dxf?download=true",
    );

    await userEvent.click(screen.getByRole("button", { name: "Tentar de novo" }));
    expect(load).toHaveBeenCalledTimes(2);
  });

  it("fecha pelo botão", async () => {
    const onOpenChange = vi.fn();
    render(<DxfViewer file={file} open onOpenChange={onOpenChange} />);
    await userEvent.click(screen.getByRole("button", { name: "Fechar" }));
    expect(onOpenChange).toHaveBeenCalledWith(false);
  });
});

describe("dxfSize", () => {
  const bounds = { minX: 10, maxX: 255, minY: -5, maxY: 115.5 };

  it("dá largura × altura na unidade do cabeçalho", () => {
    expect(dxfSize(bounds, 4)).toBe("245 × 120,5 mm");
    expect(dxfSize({ minX: 0, maxX: 2.25, minY: 0, maxY: 1 }, 1)).toBe("2,3 × 1 pol");
  });

  it("fica sem unidade quando o arquivo não diz, e sem tamanho sem desenho", () => {
    expect(dxfSize(bounds, 0)).toBe("245 × 120,5");
    expect(dxfSize(bounds, undefined)).toBe("245 × 120,5");
    expect(dxfSize(null, 4)).toBeNull();
  });
});
