import { fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import { useRecordPager } from "@foundation/ui/hooks/use-record-pager";
import { RecordDialog } from "./record-dialog";

const QUESTION = "Descartar o que você digitou?";

/** Uma lista com o registro aberto por cima; "Resolver" tira o aberto da lista, como um filtro por situação. */
function List({ start, initial = ["a", "b", "c"] }: { start: string; initial?: string[] }) {
  const [ids, setIds] = useState(initial);
  const [openId, setOpenId] = useState<string | undefined>(start);
  const pager = useRecordPager(ids, openId, setOpenId);
  return (
    <RecordDialog
      open={openId !== undefined}
      onOpenChange={() => setOpenId(undefined)}
      title="Registro"
      pager={pager}
    >
      <div key={openId}>
        <p>aberto: {openId}</p>
        <button type="button" onClick={() => setIds((list) => list.filter((id) => id !== openId))}>
          Resolver
        </button>
        <form
          onSubmit={(event) => {
            event.preventDefault();
            event.currentTarget.reset();
          }}
        >
          <input aria-label="Nota" />
          <button type="submit">Enviar</button>
        </form>
      </div>
    </RecordDialog>
  );
}

const next = () => screen.getByRole("button", { name: "Próximo" });
const previous = () => screen.getByRole("button", { name: "Anterior" });
const opened = (id: string) => expect(screen.getByText(`aberto: ${id}`)).toBeInTheDocument();

describe("anterior e próximo na janela do registro", () => {
  it("anda pela lista e para nas pontas", () => {
    render(<List start="a" />);
    expect(screen.getByText("1 de 3")).toBeInTheDocument();
    expect(previous()).toHaveAttribute("aria-disabled", "true");

    fireEvent.click(next());
    opened("b");
    fireEvent.click(next());
    opened("c");
    expect(screen.getByText("3 de 3")).toBeInTheDocument();
    expect(next()).toHaveAttribute("aria-disabled", "true");
    fireEvent.click(next());
    opened("c");
  });

  it("Alt + seta anda; dentro de um campo a tecla é do campo", () => {
    render(<List start="b" />);

    fireEvent.keyDown(screen.getByLabelText("Nota"), { key: "ArrowDown", altKey: true });
    opened("b");

    fireEvent.keyDown(screen.getByRole("button", { name: "Resolver" }), { key: "ArrowDown", altKey: true });
    opened("c");
    fireEvent.keyDown(screen.getByRole("button", { name: "Resolver" }), { key: "ArrowUp", altKey: true });
    opened("b");
  });

  it("o registro que saiu da lista guarda o lugar: o próximo é quem ficou ali", () => {
    render(<List start="b" />);
    fireEvent.click(screen.getByRole("button", { name: "Resolver" }));
    opened("b");
    expect(screen.queryByText(/ de /)).not.toBeInTheDocument();

    fireEvent.click(next());

    opened("c");
    expect(screen.getByText("2 de 2")).toBeInTheDocument();
  });

  it("aberto pelo link, fora da lista, não mostra os botões", () => {
    render(<List start="z" />);
    opened("z");
    expect(screen.queryByRole("button", { name: "Próximo" })).not.toBeInTheDocument();
  });

  it("com um campo preenchido, pergunta antes de ir ao próximo", () => {
    render(<List start="a" />);
    fireEvent.input(screen.getByLabelText("Nota"), { target: { value: "Ligar amanhã" } });

    fireEvent.click(next());
    expect(screen.getByRole("dialog", { name: QUESTION })).toBeInTheDocument();
    opened("a");

    fireEvent.click(screen.getByRole("button", { name: "Descartar" }));
    opened("b");
  });

  it("a nota já enviada não faz perguntar", () => {
    render(<List start="a" />);
    fireEvent.input(screen.getByLabelText("Nota"), { target: { value: "Ligar amanhã" } });
    fireEvent.click(screen.getByRole("button", { name: "Enviar" }));

    fireEvent.click(next());

    opened("b");
    expect(screen.queryByText(QUESTION)).not.toBeInTheDocument();
  });

  it("o conteúdo mede a largura da janela com o mesmo nome da página", () => {
    render(<List start="a" />);
    expect(screen.getByLabelText("Nota").closest("[class~='@container/page']")).toBeInTheDocument();
  });
});
