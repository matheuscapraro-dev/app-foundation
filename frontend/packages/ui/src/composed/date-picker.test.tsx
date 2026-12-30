import { fireEvent, render, screen } from "@testing-library/react";
import { beforeAll, describe, expect, it, vi } from "vitest";
import { parseIsoDate, parseTypedDate, toIsoDate } from "@foundation/ui/lib/iso-date";
import { DatePicker } from "./date-picker";

describe("datas no formato da API", () => {
  it("lê e escreve o dia local, sem pular de dia pelo fuso", () => {
    const date = parseIsoDate("2026-01-31");
    expect(date?.getFullYear()).toBe(2026);
    expect(date?.getMonth()).toBe(0);
    expect(date?.getDate()).toBe(31);
    expect(toIsoDate(date!)).toBe("2026-01-31");
  });

  it("ignora o que não é um dia", () => {
    expect(parseIsoDate("")).toBeUndefined();
    expect(parseIsoDate("31/01/2026")).toBeUndefined();
    expect(parseIsoDate(null)).toBeUndefined();
  });
});

describe("data digitada", () => {
  const now = new Date(2026, 9, 27);

  it("aceita dia/mês/ano, ano curto, sem ano e palavras", () => {
    expect(parseTypedDate("15/10/2026", now)).toBe("2026-10-15");
    expect(parseTypedDate("5/1/27", now)).toBe("2027-01-05");
    expect(parseTypedDate("15.10", now)).toBe("2026-10-15");
    expect(parseTypedDate("2026-10-15", now)).toBe("2026-10-15");
    expect(parseTypedDate("amanhã", now)).toBe("2026-10-28");
    expect(parseTypedDate(" Ontem ", now)).toBe("2026-10-26");
  });

  it("recusa dia que não existe e texto que não é data", () => {
    expect(parseTypedDate("31/02/2026", now)).toBeUndefined();
    expect(parseTypedDate("2026-02-31", now)).toBeUndefined();
    expect(parseTypedDate("semana que vem", now)).toBeUndefined();
    expect(parseTypedDate("", now)).toBeUndefined();
  });
});

describe("DatePicker", () => {
  // O calendário é carregado sob demanda; baixado antes, a prova não espera pelo import.
  // Na primeira vez, transformar o react-day-picker leva mais que os 10 s padrão numa máquina lenta.
  beforeAll(async () => {
    await import("@foundation/ui/components/calendar");
  }, 60_000);

  it("mostra a data por extenso e o vazio pelo texto de espera", () => {
    const { rerender } = render(<DatePicker aria-label="Previsão" value="2026-10-15" onChange={vi.fn()} />);
    expect(screen.getByRole("button", { name: "Previsão: 15 de out. de 2026" })).toBeInTheDocument();

    rerender(<DatePicker aria-label="Previsão" placeholder="Sem previsão" value={null} onChange={vi.fn()} />);
    expect(screen.getByRole("button", { name: "Previsão: sem data" })).toHaveTextContent("Sem previsão");
  });

  it("escolhe pelo calendário e pelos atalhos", async () => {
    const onChange = vi.fn();
    render(
      <DatePicker
        aria-label="Previsão"
        value="2026-10-15"
        presets={[{ label: "Em 1 semana", value: "2026-10-22" }]}
        onChange={onChange}
      />,
    );

    fireEvent.click(screen.getByRole("button", { name: /Previsão/ }));
    fireEvent.click(await screen.findByRole("button", { name: /20 de outubro de 2026/i }));
    expect(onChange).toHaveBeenLastCalledWith("2026-10-20");

    fireEvent.click(screen.getByRole("button", { name: /Previsão/ }));
    fireEvent.click(await screen.findByRole("button", { name: "Em 1 semana" }));
    expect(onChange).toHaveBeenLastCalledWith("2026-10-22");
  });

  it("não deixa escolher fora dos limites e apaga quando pode", async () => {
    const onChange = vi.fn();
    render(<DatePicker aria-label="Até" value="2026-10-15" min="2026-10-10" clearable onChange={onChange} />);

    fireEvent.click(screen.getByRole("button", { name: /^Até:/ }));
    expect(await screen.findByRole("button", { name: /(^|\s)9 de outubro de 2026/i })).toBeDisabled();

    fireEvent.click(screen.getByRole("button", { name: "Limpar até" }));
    expect(onChange).toHaveBeenLastCalledWith(undefined);
  });

  it("escolhe digitando a data e avisa o que não entende", async () => {
    const onChange = vi.fn();
    render(<DatePicker aria-label="Prazo" value={null} onChange={onChange} />);

    fireEvent.click(screen.getByRole("button", { name: /Prazo/ }));
    const typed = await screen.findByRole("textbox", { name: "Digitar prazo" });
    fireEvent.change(typed, { target: { value: "31/02" } });
    fireEvent.keyDown(typed, { key: "Enter" });
    expect(screen.getByRole("alert")).toHaveTextContent("dia/mês/ano");
    expect(onChange).not.toHaveBeenCalled();

    fireEvent.change(typed, { target: { value: "20/11/2026" } });
    fireEvent.keyDown(typed, { key: "Enter" });
    expect(onChange).toHaveBeenLastCalledWith("2026-11-20");
  });
});
