import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { PdfViewer, type ViewerPdf } from "./pdf-viewer";

// A biblioteca do PDF não roda no happy-dom: a prova cobre a janela e o que a pessoa vê quando o PDF não abre.
vi.mock("@foundation/ui/lib/pdf-engine", () => ({
  loadPdfEngine: () => Promise.reject(new Error("sem rede")),
}));

const files: ViewerPdf[] = [
  { id: "a", name: "Proposta.pdf", src: "/a.pdf", downloadHref: "/a.pdf?download=true" },
  { id: "b", name: "Desenho.pdf", src: "/b.pdf", openHref: false },
];

describe("PdfViewer", () => {
  it("mostra o nome, e quando o PDF não carrega oferece tentar de novo, abrir em outra aba e baixar", async () => {
    render(<PdfViewer files={files} open onOpenChange={() => {}} />);

    expect(screen.getByRole("dialog", { name: "Proposta.pdf" })).toBeInTheDocument();
    expect(await screen.findByText("O PDF não carregou")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Tentar de novo" })).toBeInTheDocument();
    expect(screen.getAllByRole("link", { name: /Abrir em outra aba/ })[0]).toHaveAttribute("href", "/a.pdf");
    expect(screen.getAllByRole("link", { name: /Baixar/ })[0]).toHaveAttribute(
      "href",
      "/a.pdf?download=true",
    );
  });

  it("passa para o próximo arquivo pelas setas, sem 'Abrir em outra aba' quando o endereço sempre baixa", async () => {
    const onIndexChange = vi.fn();
    const { rerender } = render(
      <PdfViewer files={files} open onOpenChange={() => {}} index={0} onIndexChange={onIndexChange} />,
    );
    expect(screen.getByText("1 de 2")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Arquivo anterior" })).toBeDisabled();

    await userEvent.click(screen.getByRole("button", { name: "Próximo arquivo" }));
    expect(onIndexChange).toHaveBeenCalledWith(1);

    rerender(
      <PdfViewer files={files} open onOpenChange={() => {}} index={1} onIndexChange={onIndexChange} />,
    );
    expect(screen.getByRole("dialog", { name: "Desenho.pdf" })).toBeInTheDocument();
    await screen.findByText("O PDF não carregou");
    expect(screen.queryByRole("link", { name: /Abrir em outra aba/ })).not.toBeInTheDocument();
  });

  it("só oferece Editar no arquivo que o app sabe guardar", async () => {
    const onEdit = vi.fn();
    const editable = [{ ...files[0]!, onEdit }, files[1]!];
    const { rerender } = render(<PdfViewer files={editable} open onOpenChange={() => {}} />);
    await userEvent.click(screen.getByRole("button", { name: "Editar" }));
    expect(onEdit).toHaveBeenCalledOnce();

    rerender(<PdfViewer files={editable} open onOpenChange={() => {}} index={1} />);
    expect(screen.queryByRole("button", { name: "Editar" })).not.toBeInTheDocument();
  });

  it("fecha pelo botão", async () => {
    const onOpenChange = vi.fn();
    render(<PdfViewer files={files} open onOpenChange={onOpenChange} />);
    await userEvent.click(screen.getByRole("button", { name: "Fechar" }));
    expect(onOpenChange).toHaveBeenCalledWith(false);
  });
});
