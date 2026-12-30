import { act, fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { DraftNotice } from "../composed/draft-notice";
import { readDraft, writeDraft } from "../lib/form-draft";
import { useAutoDraft, useFormDraft } from "./use-form-draft";

const text = (raw: unknown) => (typeof raw === "string" ? raw : null);

function Form({ draftKey = "nota.ana" }: { draftKey?: string }) {
  const [value, setValue] = useState("");
  const draft = useFormDraft(draftKey, text);
  return (
    <form>
      <DraftNotice
        savedAt={draft.pending?.savedAt}
        onResume={() => setValue(draft.resume() ?? "")}
        onDiscard={draft.clear}
      />
      <input
        aria-label="Observação"
        value={value}
        onChange={(event) => {
          setValue(event.target.value);
          draft.save(event.target.value || null);
        }}
      />
      <button type="button" onClick={draft.clear}>
        Salvar
      </button>
    </form>
  );
}

const type = (value: string) => fireEvent.change(screen.getByLabelText("Observação"), { target: { value } });
const settle = () => act(() => vi.advanceTimersByTime(500));

describe("useFormDraft", () => {
  beforeEach(() => {
    localStorage.clear();
    vi.useFakeTimers();
  });
  afterEach(() => vi.useRealTimers());

  it("guarda o que a pessoa digita depois de um instante", () => {
    render(<Form />);

    type("Entregar na portaria");
    expect(readDraft("nota.ana", text)).toBeNull();
    settle();

    expect(readDraft("nota.ana", text)?.value).toBe("Entregar na portaria");
  });

  it("desmontar a tela no meio do atraso não perde a última digitação", () => {
    const { unmount } = render(<Form />);

    type("Entregar na portaria");
    unmount();

    expect(readDraft("nota.ana", text)?.value).toBe("Entregar na portaria");
  });

  it("na volta, oferece retomar e devolve o texto", () => {
    writeDraft("nota.ana", "Entregar na portaria");
    render(<Form />);

    expect(screen.getByRole("status")).toHaveTextContent("Você deixou um rascunho aqui");
    expect(screen.getByLabelText("Observação")).toHaveValue("");

    fireEvent.click(screen.getByRole("button", { name: "Retomar" }));

    expect(screen.getByLabelText("Observação")).toHaveValue("Entregar na portaria");
    expect(screen.queryByRole("status")).not.toBeInTheDocument();
    expect(readDraft("nota.ana", text)?.value).toBe("Entregar na portaria");
  });

  it("descartar apaga o rascunho", () => {
    writeDraft("nota.ana", "Entregar na portaria");
    render(<Form />);

    fireEvent.click(screen.getByRole("button", { name: "Descartar" }));

    expect(screen.queryByRole("status")).not.toBeInTheDocument();
    expect(readDraft("nota.ana", text)).toBeNull();
  });

  it("sem mexer em nada, o rascunho de outra visita continua guardado", () => {
    writeDraft("nota.ana", "Entregar na portaria");
    const { unmount } = render(<Form />);
    settle();
    unmount();

    expect(readDraft("nota.ana", text)?.value).toBe("Entregar na portaria");
  });

  it("começar a digitar por cima troca o rascunho e tira o aviso", () => {
    writeDraft("nota.ana", "Entregar na portaria");
    render(<Form />);

    type("Outro texto");
    settle();

    expect(screen.queryByRole("status")).not.toBeInTheDocument();
    expect(readDraft("nota.ana", text)?.value).toBe("Outro texto");
  });

  it("salvar apaga o rascunho, mesmo com gravação pendente", () => {
    render(<Form />);

    type("Entregar na portaria");
    fireEvent.click(screen.getByRole("button", { name: "Salvar" }));
    settle();

    expect(readDraft("nota.ana", text)).toBeNull();
  });

  it("cada registro tem o seu rascunho", () => {
    writeDraft("nota.ana", "Do primeiro");
    const { rerender } = render(<Form draftKey="nota.bia" />);
    expect(screen.queryByRole("status")).not.toBeInTheDocument();

    rerender(<Form draftKey="nota.ana" />);
    expect(screen.getByRole("status")).toBeInTheDocument();
  });
});

describe("useAutoDraft", () => {
  type Order = { notes: string; lines: string[] };
  const order = (raw: unknown) => raw as Order;

  function OrderForm() {
    const [notes, setNotes] = useState("");
    const [lines, setLines] = useState<string[]>([]);
    const draft = useAutoDraft("ordem.ana", { notes, lines }, order);
    return (
      <form>
        <DraftNotice
          savedAt={draft.savedAt}
          onResume={() => {
            const saved = draft.resume();
            if (saved) {
              setNotes(saved.notes);
              setLines(saved.lines);
            }
          }}
          onDiscard={draft.clear}
        />
        <input aria-label="Notas" value={notes} onChange={(event) => setNotes(event.target.value)} />
        <button type="button" onClick={() => setLines((current) => [...current, "item"])}>
          Incluir
        </button>
        <output>{lines.length}</output>
      </form>
    );
  }

  beforeEach(() => {
    localStorage.clear();
    vi.useFakeTimers();
  });
  afterEach(() => vi.useRealTimers());

  it("guarda também o que muda por botão, e na volta devolve tudo junto", () => {
    const { unmount } = render(<OrderForm />);
    fireEvent.click(screen.getByRole("button", { name: "Incluir" }));
    fireEvent.change(screen.getByLabelText("Notas"), { target: { value: "Frete por conta deles" } });
    settle();
    unmount();

    render(<OrderForm />);
    expect(screen.getByLabelText("Notas")).toHaveValue("");
    fireEvent.click(screen.getByRole("button", { name: "Retomar" }));

    expect(screen.getByLabelText("Notas")).toHaveValue("Frete por conta deles");
    expect(screen.getByText("1")).toBeInTheDocument();
  });

  it("abrir a tela sem mudar nada não guarda, e desfazer a mudança apaga", () => {
    render(<OrderForm />);
    settle();
    expect(localStorage.length).toBe(0);

    fireEvent.change(screen.getByLabelText("Notas"), { target: { value: "x" } });
    settle();
    expect(localStorage.length).toBe(1);

    fireEvent.change(screen.getByLabelText("Notas"), { target: { value: "" } });
    settle();
    expect(localStorage.length).toBe(0);
  });
});
