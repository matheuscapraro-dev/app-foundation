import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { PdfEdit } from "@foundation/ui/lib/pdf-edit";
import { PdfEditor } from "./pdf-editor";

// O PDF.js não roda no happy-dom: a prova cobre a janela, as edições e o que sai para o app.
const mocks = vi.hoisted(() => ({ open: vi.fn(), write: vi.fn() }));
vi.mock("@foundation/ui/lib/pdf-edit-page", () => ({
  PDF_EDIT_FONT: "Foundation PDF",
  openPdfForEdit: mocks.open,
  pageText: async () => [],
  rasterizePage: vi.fn(),
}));
vi.mock("@foundation/ui/lib/pdf-edit-write", () => ({ writePdf: mocks.write }));

const TOLERANCE = { label: "Tolerância geral", text: "Consultar a tabela ISO 2768-1 médio." };

beforeEach(() => {
  mocks.write.mockReset().mockResolvedValue(new Uint8Array([37, 80, 68, 70]));
  mocks.open.mockReset().mockResolvedValue({
    document: { getPage: () => new Promise(() => undefined) },
    bytes: new Uint8Array(),
    pages: [{ width: 842, height: 595, transform: [1, 0, 0, -1, 0, 595] }],
    font: new Uint8Array(),
    measure: (text: string, size: number) => text.length * size * 0.5,
    close: vi.fn(),
  });
});

function show(props: Partial<Parameters<typeof PdfEditor>[0]> = {}) {
  const onSave = vi.fn().mockResolvedValue(undefined);
  const onOpenChange = vi.fn();
  render(
    <PdfEditor
      open
      onOpenChange={onOpenChange}
      src="/a.pdf"
      name="PDX-0001.pdf"
      readyNotes={[TOLERANCE]}
      onSave={onSave}
      {...props}
    />,
  );
  return { onSave, onOpenChange, user: userEvent.setup() };
}

describe("PdfEditor", () => {
  it("põe a nota pronta, deixa mudar o texto e entrega o PDF novo com a lista das edições", async () => {
    const { user, onSave, onOpenChange } = show();
    const save = screen.getByRole("button", { name: "Salvar PDF" });
    expect(save).toBeDisabled();
    const ready = screen.getByRole("button", { name: "Tolerância geral" });
    await waitFor(() => expect(ready).toBeEnabled());
    await user.click(ready);

    const text = screen.getByRole("textbox", { name: "Texto" });
    expect(text).toHaveValue(TOLERANCE.text);
    await user.type(text, " Vale para tudo.");
    await user.type(screen.getByRole("textbox", { name: "Tolerância superior" }), "+0,02");
    await user.click(save);

    await waitFor(() => expect(onOpenChange).toHaveBeenCalledWith(false));
    const { file, edits } = onSave.mock.calls[0]![0] as { file: File; edits: PdfEdit[] };
    expect([file.name, file.type]).toEqual(["PDX-0001.pdf", "application/pdf"]);
    expect(edits).toMatchObject([
      { kind: "note", page: 1, text: `${TOLERANCE.text} Vale para tudo.`, upper: "+0,02" },
    ]);
  });

  it("pelo teclado: a ferramenta cria no meio da página, Delete tira e desfazer traz de volta", async () => {
    const { user } = show();
    const tool = screen.getByRole("button", { name: "Medida crítica" });
    await waitFor(() => expect(tool).toBeEnabled());
    await user.click(tool);
    screen.getByRole("application").focus();
    await user.keyboard("{Enter}");
    const list = screen.getByRole("region", { name: "Neste PDF" });
    expect(within(list).getByRole("button")).toHaveTextContent("Medida crítica");

    screen.getByRole("application").focus();
    await user.keyboard("{Delete}");
    expect(screen.queryByRole("region", { name: "Neste PDF" })).not.toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Desfazer" }));
    expect(screen.getByRole("region", { name: "Neste PDF" })).toBeInTheDocument();
  });

  it("aberto por cima de outra janela, a seta não chega nela", async () => {
    const below = vi.fn();
    render(
      <div {...{ onKeyDown: below }}>
        <PdfEditor open onOpenChange={vi.fn()} src="/a.pdf" name="a.pdf" onSave={vi.fn()} />
      </div>,
    );
    const tool = screen.getByRole("button", { name: "Nota" });
    await waitFor(() => expect(tool).toBeEnabled());
    tool.focus();
    await userEvent.keyboard("{ArrowRight}");
    expect(below).not.toHaveBeenCalled();
  });

  it("se salvar falhar, diz por quê e guarda o trabalho; sair sem salvar pede confirmação", async () => {
    const { user, onOpenChange } = show({ onSave: vi.fn().mockRejectedValue(new Error("Sem espaço.")) });
    const ready = screen.getByRole("button", { name: "Tolerância geral" });
    await waitFor(() => expect(ready).toBeEnabled());
    await user.click(ready);
    await user.click(screen.getByRole("button", { name: "Salvar PDF" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Sem espaço.");
    expect(screen.getByRole("textbox", { name: "Texto" })).toHaveValue(TOLERANCE.text);

    await user.click(screen.getByRole("button", { name: "Fechar" }));
    expect(onOpenChange).not.toHaveBeenCalled();
    await user.click(await screen.findByRole("button", { name: "Sair sem salvar" }));
    expect(onOpenChange).toHaveBeenCalledWith(false);
  });

  it("reabre com as edições salvas e avisa quando a página vai virar imagem", async () => {
    show({
      initialEdits: [{ id: "e", page: 1, kind: "erase", area: { x: 10, y: 10, width: 50, height: 20 } }],
    });
    expect(await screen.findByRole("region", { name: "Neste PDF" })).toHaveTextContent("vira imagem");
    expect(screen.getByRole("button", { name: "Salvar PDF" })).toBeDisabled();
  });

  it("oferece tentar de novo quando o PDF não abre", async () => {
    mocks.open.mockRejectedValueOnce(new Error("rede"));
    const { user } = show();
    await user.click(await screen.findByRole("button", { name: "Tentar de novo" }));
    expect(await screen.findByRole("application")).toBeInTheDocument();
  });
});
