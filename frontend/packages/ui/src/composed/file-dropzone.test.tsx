import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { FileDropzone } from "./file-dropzone";
import { FileItem } from "./file-item";

const pdf = () => new File(["%PDF"], "a.pdf", { type: "application/pdf" });

describe("FileDropzone", () => {
  it("entrega o que é solto, colado ou escolhido no seletor", () => {
    const onFiles = vi.fn();
    const { container } = render(<FileDropzone onFiles={onFiles} hint="PDF até 50 MB" />);
    const zone = container.querySelector('[data-slot="file-dropzone"]')!;

    fireEvent.drop(zone, { dataTransfer: { files: [pdf()], types: ["Files"] } });
    fireEvent.paste(zone, { clipboardData: { files: [pdf()] } });
    fireEvent.change(container.querySelector('input[type="file"]')!, { target: { files: [pdf()] } });

    expect(onFiles).toHaveBeenCalledTimes(3);
    expect(screen.getByRole("button", { name: "Escolher arquivos" })).toHaveAccessibleDescription(
      "PDF até 50 MB",
    );
  });

  it("mostra que vai receber enquanto arrasta, e desligada não recebe nada", () => {
    const onFiles = vi.fn();
    const { container, rerender } = render(<FileDropzone onFiles={onFiles} />);
    const zone = container.querySelector('[data-slot="file-dropzone"]')!;

    fireEvent.dragEnter(zone, { dataTransfer: { types: ["Files"] } });
    expect(screen.getByText("Solte para enviar")).toBeInTheDocument();

    rerender(<FileDropzone onFiles={onFiles} disabled />);
    fireEvent.drop(zone, { dataTransfer: { files: [pdf()], types: ["Files"] } });
    expect(onFiles).not.toHaveBeenCalled();
    expect(screen.getByRole("button", { name: "Escolher arquivos" })).toBeDisabled();
  });

  it("só um arquivo quando não é múltiplo", () => {
    const onFiles = vi.fn();
    const { container } = render(<FileDropzone onFiles={onFiles} multiple={false} />);

    fireEvent.drop(container.querySelector('[data-slot="file-dropzone"]')!, {
      dataTransfer: { files: [pdf(), pdf()], types: ["Files"] },
    });

    expect(onFiles).toHaveBeenCalledWith([expect.any(File)]);
  });
});

describe("FileItem", () => {
  it("anuncia o andamento do envio e mostra o erro no lugar da linha de baixo", () => {
    const { rerender } = render(
      <FileItem name="contrato.pdf" status="uploading" progress={42.4} meta="1 MB" />,
    );

    expect(screen.getByRole("progressbar", { name: "Enviando contrato.pdf" })).toHaveAttribute(
      "aria-valuenow",
      "42",
    );
    expect(screen.queryByText("1 MB")).not.toBeInTheDocument();

    rerender(<FileItem name="contrato.pdf" status="error" error="Passa de 50 MB." />);
    expect(screen.getByRole("alert")).toHaveTextContent("Passa de 50 MB.");
  });
});
