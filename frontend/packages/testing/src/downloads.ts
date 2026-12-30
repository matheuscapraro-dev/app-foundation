// O download de uma lista, na prova: passa pela janela da casca (o que baixar, CSV) e devolve o que o
// arquivo traz. O CSV é o formato que se lê linha a linha; o visual do Excel e do PDF é provado na casca.
import { screen, waitFor, within } from "@testing-library/react";
import { vi } from "vitest";

type Click = { click: (element: Element) => Promise<void> };

// A janela é baixada sob demanda, e a lista pode ter várias páginas: passa do segundo de espera padrão.
const SLOW = { timeout: 15_000 };

/** Guarda os arquivos que a tela baixa, sem o navegador: use uma vez por prova, antes de clicar. */
export function captureDownloads() {
  const files: { name: string; blob: Blob }[] = [];
  let last = new Blob();
  const create = vi.spyOn(URL, "createObjectURL").mockImplementation((blob) => {
    last = blob as Blob;
    return "blob:download";
  });
  const revoke = vi.spyOn(URL, "revokeObjectURL").mockImplementation(() => undefined);
  const click = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (
    this: HTMLAnchorElement,
  ) {
    files.push({ name: this.download, blob: last });
  });

  return {
    files,
    /**
     * Abre "Baixar contas", escolhe o recorte (o primeiro, se não disser) e o CSV, leva todas as colunas e
     * devolve as linhas do arquivo, com o cabeçalho.
     */
    async downloadCsv(user: Click, items: string, scope?: string | RegExp): Promise<string[]> {
      const before = files.length;
      await user.click(await screen.findByRole("button", { name: `Baixar ${items}` }, SLOW));
      const dialog = within(await screen.findByRole("dialog", { name: `Baixar ${items}` }, SLOW));
      if (scope) await user.click(dialog.getByRole("radio", { name: scope }));
      await user.click(dialog.getByRole("radio", { name: "CSV" }));
      await user.click(dialog.getByRole("button", { name: "Todas" }));
      await user.click(dialog.getByRole("button", { name: "Baixar" }));
      await waitFor(() => {
        if (files.length === before) throw new Error("O arquivo ainda não foi baixado.");
      }, SLOW);
      return (await files.at(-1)!.blob.text()).replace(/^\uFEFF/, "").split("\r\n");
    },
    restore() {
      create.mockRestore();
      revoke.mockRestore();
      click.mockRestore();
    },
  };
}
