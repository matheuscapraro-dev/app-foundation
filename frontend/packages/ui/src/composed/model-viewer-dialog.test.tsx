import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { useEffect, useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { ModelViewerDialog, type ModelViewerDialogItem } from "@foundation/ui/composed/model-viewer-dialog";
import { markMeasureEscape } from "@foundation/ui/lib/model-escape";

// O visualizador de verdade precisa de WebGL: aqui ele é um dublê que diz qual peça mostra e, com medida na tela,
// marca o Esc na captura, como o de verdade.
const measuring = { value: false };
function FakeViewer({ src, title }: { src: string; title: string }) {
  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (event.key === "Escape" && measuring.value) markMeasureEscape(event);
    };
    window.addEventListener("keydown", onKey, true);
    return () => window.removeEventListener("keydown", onKey, true);
  }, []);
  return <div role="img" aria-label={`3D de ${title}`} data-src={src} />;
}
vi.mock("@foundation/ui/composed/model-viewer", () => ({ ModelViewer: FakeViewer }));

const items: ModelViewerDialogItem[] = [
  {
    id: "a",
    title: "Suporte",
    subtitle: "suporte.step",
    src: "/a.glb",
    facts: [
      { label: "Material", value: "Aço SAE 1045" },
      { label: "Quantidade", value: "10 un" },
    ],
  },
  { id: "b", title: "Flange", src: "/b.glb" },
  { id: "c", title: "Chapa", poster: "/c.svg" },
];

function Harness({ onClose = () => {} }: { onClose?: () => void }) {
  const [index, setIndex] = useState(0);
  const [open, setOpen] = useState(true);
  return (
    <ModelViewerDialog
      items={items}
      open={open}
      onOpenChange={(next) => {
        setOpen(next);
        if (!next) onClose();
      }}
      index={index}
      onIndexChange={setIndex}
    />
  );
}

describe("ModelViewerDialog", () => {
  it("mostra a peça, a ficha e passa para as outras pelas setas", async () => {
    render(<Harness />);
    const dialog = await screen.findByRole("dialog", { name: "Suporte" });
    expect(screen.getByText("suporte.step")).toBeInTheDocument();
    expect(screen.getByRole("img", { name: "3D de Suporte" })).toHaveAttribute("data-src", "/a.glb");
    expect(screen.getByText("Aço SAE 1045")).toBeInTheDocument();
    expect(screen.getByText("1 de 3")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Peça anterior" })).toBeDisabled();

    fireEvent.click(screen.getByRole("button", { name: "Próxima peça" }));
    expect(await screen.findByRole("img", { name: "3D de Flange" })).toBeInTheDocument();

    // Pelo teclado, fora do visualizador.
    fireEvent.keyDown(dialog, { key: "ArrowRight" });
    // Sem 3D: o desenho, sem as dicas do visualizador.
    expect(await screen.findByRole("img", { name: "Desenho de Chapa" })).toHaveAttribute("src", "/c.svg");
    expect(screen.queryByRole("list", { name: "Como usar" })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Próxima peça" })).toBeDisabled();
    fireEvent.keyDown(dialog, { key: "ArrowLeft" });
    expect(await screen.findByRole("img", { name: "3D de Flange" })).toBeInTheDocument();
  });

  it("as setas dentro do visualizador são dele", async () => {
    render(<Harness />);
    const viewer = await screen.findByRole("img", { name: "3D de Suporte" });
    fireEvent.keyDown(viewer, { key: "ArrowRight" });
    expect(screen.getByRole("img", { name: "3D de Suporte" })).toBeInTheDocument();
  });

  it("Esc com medida na tela não fecha; sem medida, fecha", async () => {
    const onClose = vi.fn();
    render(<Harness onClose={onClose} />);
    await screen.findByRole("dialog", { name: "Suporte" });

    measuring.value = true;
    fireEvent.click(screen.getByRole("button", { name: "Próxima peça" }));
    await screen.findByRole("img", { name: "3D de Flange" });
    fireEvent.keyDown(document.activeElement ?? document.body, { key: "Escape" });
    expect(screen.getByRole("dialog")).toBeInTheDocument();
    expect(onClose).not.toHaveBeenCalled();

    measuring.value = false;
    fireEvent.click(screen.getByRole("button", { name: "Peça anterior" }));
    await screen.findByRole("img", { name: "3D de Suporte" });
    fireEvent.keyDown(document.activeElement ?? document.body, { key: "Escape" });
    await waitFor(() => expect(onClose).toHaveBeenCalled());
  });
});
