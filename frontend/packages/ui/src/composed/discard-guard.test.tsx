import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { RecordDialog } from "./record-dialog";
import { ResponsiveDialog, ResponsiveDialogClose } from "./responsive-dialog";

const QUESTION = "Descartar o que você digitou?";

function renderForm(onOpenChange: (open: boolean) => void, confirmDiscard?: boolean) {
  return render(
    <ResponsiveDialog
      open
      onOpenChange={onOpenChange}
      title="Novo fornecedor"
      confirmDiscard={confirmDiscard}
    >
      <input aria-label="Buscar" />
      <form>
        <input aria-label="Nome" />
        <ResponsiveDialogClose>Cancelar</ResponsiveDialogClose>
      </form>
    </ResponsiveDialog>,
  );
}

const pressEscape = () => fireEvent.keyDown(document.activeElement ?? document.body, { key: "Escape" });

describe("a janela guarda o que foi digitado", () => {
  it("sem nada digitado, o Esc fecha direto", () => {
    const onOpenChange = vi.fn();
    renderForm(onOpenChange);
    screen.getByLabelText("Nome").focus();

    pressEscape();

    expect(onOpenChange).toHaveBeenCalledWith(false);
    expect(screen.queryByText(QUESTION)).not.toBeInTheDocument();
  });

  it("com um campo do formulário alterado, o Esc pergunta antes e só fecha em Descartar", () => {
    const onOpenChange = vi.fn();
    renderForm(onOpenChange);
    const name = screen.getByLabelText("Nome");
    name.focus();
    fireEvent.input(name, { target: { value: "Usinagem Sul" } });

    pressEscape();

    expect(onOpenChange).not.toHaveBeenCalled();
    expect(screen.getByRole("dialog", { name: QUESTION })).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Descartar" }));
    expect(onOpenChange).toHaveBeenCalledExactlyOnceWith(false);
  });

  it("Continuar editando volta ao formulário com o que estava escrito", () => {
    const onOpenChange = vi.fn();
    renderForm(onOpenChange);
    const name = screen.getByLabelText<HTMLInputElement>("Nome");
    name.focus();
    fireEvent.input(name, { target: { value: "Usinagem Sul" } });
    pressEscape();

    fireEvent.click(screen.getByRole("button", { name: "Continuar editando" }));

    expect(onOpenChange).not.toHaveBeenCalled();
    expect(name.value).toBe("Usinagem Sul");
  });

  it("Cancelar é de propósito: fecha sem perguntar", () => {
    const onOpenChange = vi.fn();
    renderForm(onOpenChange);
    fireEvent.input(screen.getByLabelText("Nome"), { target: { value: "Usinagem Sul" } });

    fireEvent.click(screen.getByRole("button", { name: "Cancelar" }));

    expect(onOpenChange).toHaveBeenCalledWith(false);
    expect(screen.queryByText(QUESTION)).not.toBeInTheDocument();
  });

  it("campo fora de um formulário (a busca de uma lista) não conta", () => {
    const onOpenChange = vi.fn();
    renderForm(onOpenChange);
    const search = screen.getByLabelText("Buscar");
    search.focus();
    fireEvent.input(search, { target: { value: "sul" } });

    pressEscape();

    expect(onOpenChange).toHaveBeenCalledWith(false);
  });

  it("confirmDiscard={false} desliga a pergunta", () => {
    const onOpenChange = vi.fn();
    renderForm(onOpenChange, false);
    const name = screen.getByLabelText("Nome");
    name.focus();
    fireEvent.input(name, { target: { value: "Usinagem Sul" } });

    pressEscape();

    expect(onOpenChange).toHaveBeenCalledWith(false);
  });

  it("depois que o app fecha a janela (salvou), a próxima abertura começa limpa", () => {
    const onOpenChange = vi.fn();
    const view = renderForm(onOpenChange);
    fireEvent.input(screen.getByLabelText("Nome"), { target: { value: "Usinagem Sul" } });

    const closed = (
      <ResponsiveDialog open={false} onOpenChange={onOpenChange} title="Novo fornecedor">
        <form />
      </ResponsiveDialog>
    );
    view.rerender(closed);
    view.rerender(
      <ResponsiveDialog open onOpenChange={onOpenChange} title="Novo fornecedor">
        <form>
          <input aria-label="Nome" />
        </form>
      </ResponsiveDialog>,
    );
    screen.getByLabelText("Nome").focus();
    pressEscape();

    expect(onOpenChange).toHaveBeenCalledWith(false);
    expect(screen.queryByText(QUESTION)).not.toBeInTheDocument();
  });

  it("a janela de registro também pergunta", () => {
    const onOpenChange = vi.fn();
    render(
      <RecordDialog open onOpenChange={onOpenChange} title="Ordem de compra">
        <form>
          <textarea aria-label="Observações" />
        </form>
      </RecordDialog>,
    );
    const notes = screen.getByLabelText("Observações");
    notes.focus();
    fireEvent.input(notes, { target: { value: "Entregar pela manhã" } });

    pressEscape();

    expect(onOpenChange).not.toHaveBeenCalled();
    expect(screen.getByRole("dialog", { name: QUESTION })).toBeInTheDocument();
  });
});

describe("o painel lateral e o bloco sem <form>", () => {
  it("o painel com confirmDiscard pergunta antes de fechar com o formulário alterado", async () => {
    const { SidePanel, SidePanelBody, SidePanelHeader } = await import("./side-panel");
    const onOpenChange = vi.fn();
    render(
      <SidePanel open onOpenChange={onOpenChange} confirmDiscard>
        <SidePanelHeader title="Editar contato" />
        <SidePanelBody>
          <form>
            <input aria-label="Cargo" />
          </form>
        </SidePanelBody>
      </SidePanel>,
    );
    const role = screen.getByLabelText("Cargo");
    role.focus();
    fireEvent.input(role, { target: { value: "Compras" } });

    pressEscape();

    expect(onOpenChange).not.toHaveBeenCalled();
    expect(screen.getByRole("dialog", { name: QUESTION })).toBeInTheDocument();
  });

  it("sem pedir, o painel fecha direto (muito painel salva sozinho)", async () => {
    const { SidePanel, SidePanelBody, SidePanelHeader } = await import("./side-panel");
    const onOpenChange = vi.fn();
    render(
      <SidePanel open onOpenChange={onOpenChange}>
        <SidePanelHeader title="Contato" />
        <SidePanelBody>
          <form>
            <input aria-label="Cargo" />
          </form>
        </SidePanelBody>
      </SidePanel>,
    );
    const role = screen.getByLabelText("Cargo");
    role.focus();
    fireEvent.input(role, { target: { value: "Compras" } });

    pressEscape();

    expect(onOpenChange).toHaveBeenCalledWith(false);
  });

  it("campo fora de <form> conta quando o bloco é marcado com data-unsaved-fields", () => {
    const onOpenChange = vi.fn();
    render(
      <ResponsiveDialog open onOpenChange={onOpenChange} title="Roteiro">
        <div data-unsaved-fields>
          <input aria-label="Operação" />
        </div>
      </ResponsiveDialog>,
    );
    const operation = screen.getByLabelText("Operação");
    operation.focus();
    fireEvent.input(operation, { target: { value: "Fresar" } });

    pressEscape();

    expect(onOpenChange).not.toHaveBeenCalled();
    expect(screen.getByRole("dialog", { name: QUESTION })).toBeInTheDocument();
  });

  it("a tela diz por unsaved que há mudança feita por botão", () => {
    const onOpenChange = vi.fn();
    render(
      <ResponsiveDialog open onOpenChange={onOpenChange} title="Roteiro" unsaved>
        <button type="button">Subir etapa</button>
      </ResponsiveDialog>,
    );
    screen.getByRole("button", { name: "Subir etapa" }).focus();

    pressEscape();

    expect(onOpenChange).not.toHaveBeenCalled();
    expect(screen.getByRole("dialog", { name: QUESTION })).toBeInTheDocument();
  });
});
