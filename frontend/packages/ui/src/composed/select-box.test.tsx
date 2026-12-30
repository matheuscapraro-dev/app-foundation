import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeAll, describe, expect, it, vi } from "vitest";
import { TooltipProvider } from "@foundation/ui/components/tooltip";
import { SelectBox } from "./select-box";

const FEW = [
  { value: "owner", label: "Dono", description: "Pode tudo" },
  { value: "member", label: "Membro" },
];

const MANY = ["Acre", "Bahia", "Ceará", "Goiás", "Maranhão", "Pará", "Paraná", "Piauí", "Sergipe"].map(
  (label) => ({ value: label.toLowerCase(), label }),
);

describe("SelectBox", () => {
  // A lista com busca é carregada sob demanda; baixada antes, a prova não espera pelo import.
  beforeAll(async () => {
    await import("@foundation/ui/composed/select-box-search");
  }, 60_000);

  it("mostra a escolha no gatilho e o texto de espera sem escolha", () => {
    const { rerender } = render(
      <SelectBox aria-label="Papel" options={FEW} value="member" onValueChange={vi.fn()} />,
    );
    expect(screen.getByRole("combobox", { name: "Papel" })).toHaveTextContent("Membro");

    rerender(
      <SelectBox
        aria-label="Papel"
        placeholder="Escolha"
        options={FEW}
        value={null}
        onValueChange={vi.fn()}
      />,
    );
    expect(screen.getByRole("combobox", { name: "Papel" })).toHaveTextContent("Escolha");
  });

  it("escolhe numa lista curta", async () => {
    const user = userEvent.setup();
    const onValueChange = vi.fn();
    render(<SelectBox aria-label="Papel" options={FEW} value="member" onValueChange={onValueChange} />);

    await user.click(screen.getByRole("combobox", { name: "Papel" }));
    await user.click(await screen.findByRole("option", { name: /Dono/ }));
    expect(onValueChange).toHaveBeenLastCalledWith("owner");
  });

  it("com muitas opções, busca e escolhe", async () => {
    const onValueChange = vi.fn();
    render(<SelectBox aria-label="Estado" options={MANY} value={null} onValueChange={onValueChange} />);

    fireEvent.click(await screen.findByRole("combobox", { name: /Estado/ }));
    fireEvent.change(await screen.findByPlaceholderText("Buscar..."), { target: { value: "para" } });
    expect(screen.queryByRole("option", { name: "Bahia" })).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("option", { name: "Paraná" }));
    expect(onValueChange).toHaveBeenLastCalledWith("paraná");
  });

  it("a busca olha os textos da opção, nunca o id, e ignora acentos", async () => {
    const options = [
      { value: "01a1a19d-6fca-7ba5-bc06-cc4853692f0c", label: "Acrílico PMMA Preto" },
      { value: "01a1a19d-7020-7ba5-bc06-cc4853695f10", label: "Aço Carbono SAE 1020", keywords: ["chapa"] },
    ];
    const many = [...options, ...MANY];
    render(<SelectBox aria-label="Material" options={many} value={null} onValueChange={vi.fn()} />);

    fireEvent.click(await screen.findByRole("combobox", { name: /Material/ }));
    const search = await screen.findByPlaceholderText("Buscar...");
    fireEvent.change(search, { target: { value: "1020" } });
    expect(screen.getByRole("option", { name: "Aço Carbono SAE 1020" })).toBeInTheDocument();
    expect(screen.queryByRole("option", { name: "Acrílico PMMA Preto" })).not.toBeInTheDocument();

    fireEvent.change(search, { target: { value: "aco chapa" } });
    expect(screen.getByRole("option", { name: "Aço Carbono SAE 1020" })).toBeInTheDocument();
    expect(screen.queryByRole("option", { name: "Bahia" })).not.toBeInTheDocument();
  });

  it("a busca põe no topo o que casa melhor e esconde o resto", async () => {
    const options = [
      { value: "a", label: "Acrílico (PMMA) PMMA Preto", group: "Acrílico (PMMA)" },
      { value: "b", label: "Liga 10200", group: "Outros" },
      { value: "c", label: "Aço Carbono SAE 1010/1020", group: "Aço Carbono SAE" },
      ...MANY,
    ];
    render(<SelectBox aria-label="Material" options={options} value={null} onValueChange={vi.fn()} />);

    fireEvent.click(await screen.findByRole("combobox", { name: /Material/ }));
    fireEvent.change(await screen.findByPlaceholderText("Buscar..."), { target: { value: "1020" } });
    const shown = screen.getAllByRole("option").map((option) => option.textContent);
    expect(shown).toEqual(["Aço Carbono SAE 1010/1020", "Liga 10200"]);
  });

  it("nome longo: inteiro na lista e, cortado no gatilho, inteiro na dica", async () => {
    const long = "[Compósito] Fibra de Vidro HSHT (Alta densidade e Alta Temperatura)";
    const options = [{ value: "long", label: long }, ...MANY];
    const widths = vi.spyOn(HTMLElement.prototype, "scrollWidth", "get").mockImplementation(function (
      this: HTMLElement,
    ) {
      return this.textContent === long ? 400 : 0;
    });
    try {
      render(
        <TooltipProvider delay={0}>
          <SelectBox aria-label="Material" options={options} value="long" onValueChange={vi.fn()} />
        </TooltipProvider>,
      );
      const trigger = await screen.findByRole("combobox", { name: /Material/ });
      expect(trigger).toHaveTextContent(long);
      const label = await screen.findByText(long);
      expect(label).toHaveAttribute("data-cut");
      await userEvent.setup().hover(label);
      await waitFor(() => expect(screen.getAllByText(long)).toHaveLength(2));

      fireEvent.click(trigger);
      const option = await screen.findByRole("option", { name: long });
      expect(option.querySelector(".truncate")).toBeNull();
    } finally {
      widths.mockRestore();
    }
  });

  it("tira a escolha quando pode", () => {
    const onValueChange = vi.fn();
    render(
      <SelectBox aria-label="Papel" clearable options={FEW} value="owner" onValueChange={onValueChange} />,
    );

    fireEvent.click(screen.getByRole("button", { name: "Limpar papel" }));
    expect(onValueChange).toHaveBeenLastCalledWith(null);
  });
});
