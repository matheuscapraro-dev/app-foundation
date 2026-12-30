import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { readXlsx } from "hucre/xlsx";
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from "vitest";
import { notifySuccess, notifyWarning } from "@foundation/app-shell/lib/notify";
import { renderScreen, someone } from "@foundation/app-shell/test/render";
import { collectRows, type SheetSource } from "./collect";
import { displayText, type SheetColumn } from "./column";
import { toCsv } from "./csv";
import { ExportButton } from "./export-button";
import { printSheetElement } from "./print";
import { datedName, type SheetExport } from "./sheet";
import { columnLetter, tabName, toXlsx } from "./xlsx";

vi.mock("@foundation/app-shell/lib/notify", () => ({
  notifyError: vi.fn(),
  notifySuccess: vi.fn(),
  notifyWarning: vi.fn(),
}));

type Row = { name: string; status: string; value: number | null; dueOn: string; seenAt?: string };

const columns: SheetColumn<Row>[] = [
  { header: "Nome", value: (row) => row.name, href: (row) => `/deals/${row.name}` },
  { header: "Situação", value: (row) => row.status, groupable: true },
  { header: "Valor", value: (row) => row.value, kind: "currency" },
  { header: "Vencimento", value: (row) => row.dueOn, kind: "date" },
  { header: "Visto em", value: (row) => row.seenAt, kind: "datetime", optional: true },
];

const rows: Row[] = [
  { name: "Aço", status: "Aberta", value: 1234.5, dueOn: "2026-12-01", seenAt: "2026-12-01T14:30:00" },
  { name: "=SOMA(A1)", status: "Paga", value: 100, dueOn: "2026-12-15" },
  { name: "Cobre", status: "Aberta", value: null, dueOn: "2027-01-10" },
];

/** Uma lista paginada de mentira. */
function source<T>(list: readonly T[]): SheetSource<T> & { calls: number[] } {
  const calls: number[] = [];
  const fetch = async (page: number, pageSize: number) => {
    calls.push(page);
    return {
      items: list.slice((page - 1) * pageSize, page * pageSize),
      totalCount: list.length,
      totalPages: Math.max(1, Math.ceil(list.length / pageSize)),
    };
  };
  return Object.assign(fetch, { calls });
}

const numbers = (from: number, total: number) => Array.from({ length: total }, (_, index) => from + index);

function captureFiles() {
  const files: { blob: Blob; name: string }[] = [];
  let last: Blob;
  vi.spyOn(URL, "createObjectURL").mockImplementation((blob) => {
    last = blob as Blob;
    return "blob:planilha";
  });
  vi.spyOn(URL, "revokeObjectURL").mockImplementation(() => undefined);
  vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (this: HTMLAnchorElement) {
    files.push({ blob: last, name: this.download });
  });
  return files;
}

const csvLines = async (blob: Blob) => (await blob.text()).replace(/^\uFEFF/, "").split("\r\n");

const sheet: SheetExport<Row> = {
  fileName: "contas",
  title: "Contas",
  columns,
  scopes: [
    { id: "screen", label: "O que está na tela", count: 1, sources: source(rows.slice(0, 1)) },
    { id: "all", label: "Todas as contas", sources: [source(rows.slice(0, 2)), source(rows.slice(2))] },
  ],
};

beforeEach(() => localStorage.clear());

afterEach(() => {
  vi.clearAllMocks();
  vi.restoreAllMocks();
});

describe("as linhas", () => {
  it("junta as páginas de várias fontes, uma depois da outra", async () => {
    const first = source(numbers(1, 5));
    const onProgress = vi.fn();
    const result = await collectRows([first, source<number>([]), source(numbers(10, 2))], {
      pageSize: 2,
      onProgress,
    });
    expect(result).toEqual({ rows: [1, 2, 3, 4, 5, 10, 11], truncated: false });
    expect(first.calls).toEqual([1, 2, 3]);
    expect(onProgress).toHaveBeenLastCalledWith(7);
  });

  it("para no máximo e avisa que ficou algo de fora, mesmo na fonte seguinte", async () => {
    const five = () => source(numbers(1, 5));
    expect(await collectRows(five(), { pageSize: 2, max: 3 })).toEqual({ rows: [1, 2, 3], truncated: true });
    expect(await collectRows([five(), source<number>([])], { max: 5 })).toMatchObject({ truncated: false });
    expect(await collectRows([five(), five()], { max: 5 })).toMatchObject({ truncated: true });
    // O que o período tira não conta para o máximo.
    const even = await collectRows(five(), { max: 2, keep: (value) => value % 2 === 0 });
    expect(even).toEqual({ rows: [2, 4], truncated: false });
  });

  it("para de buscar quando a janela fecha", async () => {
    const controller = new AbortController();
    const list = source(numbers(1, 10));
    const reading = collectRows(list, {
      pageSize: 2,
      signal: controller.signal,
      onProgress: () => controller.abort(),
    });
    await expect(reading).rejects.toThrow();
    expect(list.calls).toEqual([1]);
  });
});

describe("CSV", () => {
  it("sai como o Excel em português abre, com datas e decimais em português", () => {
    const [header, first] = toCsv(columns, rows).split("\r\n");
    expect(header).toBe("﻿Nome;Situação;Valor;Vencimento;Visto em");
    expect(first).toBe("Aço;Aberta;1234,5;01/12/2026;01/12/2026 14:30");
  });

  it("não deixa texto virar fórmula, sem estragar telefone, e protege separador e aspas", () => {
    const text: SheetColumn<string>[] = [{ header: "Texto", value: (row) => row }];
    const lines = toCsv(text, ["=1+1", "@cmd", "-A1", "+55 (11) 9999-0000", "-12", 'a; "b"']).split("\r\n");
    expect(lines.slice(1)).toEqual(["'=1+1", "'@cmd", "'-A1", "+55 (11) 9999-0000", "-12", '"a; ""b"""']);
  });

  it("escreve porcentagem, sim ou não e vazio", () => {
    const one: SheetColumn<null>[] = [
      { header: "a", value: () => 0.082, kind: "percent" },
      { header: "b", value: () => true },
      { header: "c", value: () => undefined },
    ];
    expect(toCsv(one, [null]).split("\r\n")[1]).toBe("8,2%;Sim;");
  });
});

describe("Excel", () => {
  const document = { title: "Contas", columns, rows, about: [{ label: "O que entra", value: "Tudo" }] };
  const read = async (bytes: Uint8Array) => (await readXlsx(bytes, { readStyles: true })).sheets;

  it("leva datas e valores de verdade, com filtro, cabeçalho preso, link e total", async () => {
    const [data, about] = await read(await toXlsx(document, { origin: "https://app.test" }));
    expect(data!.rows[0]).toEqual(["Nome", "Situação", "Valor", "Vencimento", "Visto em"]);
    expect(data!.rows[1]!.slice(0, 3)).toEqual(["Aço", "Aberta", 1234.5]);
    expect(data!.rows[1]![3]).toEqual(new Date("2026-12-01T00:00:00Z"));
    expect(data!.rows[1]![4]).toEqual(new Date("2026-12-01T14:30:00Z"));
    // Texto que parece fórmula continua texto.
    expect(data!.rows[2]![0]).toBe("=SOMA(A1)");
    expect(data!.cells?.get("2,0")?.formula).toBeUndefined();
    expect(data!.cells?.get("1,0")?.hyperlink?.target).toBe("https://app.test/deals/A%C3%A7o");
    expect(data!.rows[4]!.slice(0, 3)).toEqual(["Total", null, 1334.5]);
    expect(data!.cells?.get("4,2")?.formula).toBe("SUBTOTAL(109,C2:C4)");
    expect(data!.autoFilter?.range).toBe("A1:E4");
    expect(data!.freezePane).toMatchObject({ rows: 1, columns: 1 });
    expect(about!.name).toBe("Sobre");
    expect(about!.rows).toContainEqual(["O que entra", "Tudo"]);
  });

  it("separa em abas pelo valor da coluna", async () => {
    const sheets = await read(await toXlsx(document, { groupBy: columns[1] }));
    expect(sheets.map((tab) => tab.name)).toEqual(["Aberta", "Paga", "Sobre"]);
    expect(sheets[0]!.rows).toHaveLength(4);
    expect(sheets[1]!.rows).toHaveLength(2);
  });

  it("dá à aba um nome que o Excel aceita", () => {
    const taken = new Set(["sobre"]);
    expect(tabName("Sobre", taken)).toBe("Sobre (2)");
    expect(tabName("A/B: [teste]", taken)).toBe("A B teste");
    expect(tabName("x".repeat(40), taken)).toBe("x".repeat(31));
    expect(tabName("x".repeat(40), taken)).toBe(`${"x".repeat(27)} (2)`);
    expect(tabName("''", taken)).toBe("Dados");
    expect([0, 25, 26, 701, 702].map(columnLetter)).toEqual(["A", "Z", "AA", "ZZ", "AAA"]);
  });
});

it("monta a folha do PDF com o total, sem deixar texto virar HTML", () => {
  const list = [{ ...rows[0]!, name: "<img src=x>" }, rows[1]!];
  const page = printSheetElement({ title: "Contas", columns, rows: list, about: [] });
  expect(page.querySelector("img")).toBeNull();
  expect(page.querySelector("td")?.textContent).toBe("<img src=x>");
  const total = [...page.querySelectorAll(".total td")].map((cell) => cell.textContent);
  expect(total).toEqual(["Total", "", displayText(1334.5, "currency"), "", ""]);
});

describe("a janela", () => {
  // O código dela só é baixado ao abrir; a primeira vez, na prova, passa do tempo de espera.
  beforeAll(async () => void (await import("./export-dialog")), 60_000);

  const open = async () => {
    const user = userEvent.setup();
    renderScreen(<ExportButton iconOnly items="contas" load={async () => sheet} />, { me: someone });
    await user.click(await screen.findByRole("button", { name: "Baixar contas" }));
    return { user, dialog: await screen.findByRole("dialog", { name: "Baixar contas" }) };
  };

  it("baixa o Excel do que está na tela por padrão, sem as colunas opcionais", async () => {
    const files = captureFiles();
    const { user, dialog } = await open();
    expect(within(dialog).getByText("4 de 5")).toBeInTheDocument();
    await user.click(within(dialog).getByRole("button", { name: "Baixar" }));

    await waitFor(() => expect(notifySuccess).toHaveBeenCalledWith("Arquivo com 1 linha baixado."));
    expect(files[0]!.name).toBe(`${datedName("contas")}.xlsx`);
    const { sheets } = await readXlsx(new Uint8Array(await files[0]!.blob.arrayBuffer()));
    expect(sheets[0]!.rows[0]).toEqual(["Nome", "Situação", "Valor", "Vencimento"]);
    const company = sheets[1]!.rows.find((row) => row[0] === "Empresa");
    expect(company?.[1]).toBe("Oficina Norte");
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
  });

  it("baixa tudo em CSV com as colunas escolhidas e lembra na próxima vez", async () => {
    const files = captureFiles();
    const { user, dialog } = await open();
    await user.click(within(dialog).getByRole("radio", { name: /Todas as contas/ }));
    await user.click(within(dialog).getByRole("radio", { name: "CSV" }));
    await user.click(within(dialog).getByRole("button", { name: "Nenhuma" }));
    expect(within(dialog).getByRole("button", { name: "Baixar" })).toBeDisabled();
    await user.click(within(dialog).getByRole("checkbox", { name: "Nome" }));
    await user.click(within(dialog).getByRole("button", { name: "Baixar" }));

    await waitFor(() => expect(files).toHaveLength(1));
    expect(await csvLines(files[0]!.blob)).toEqual(["Nome", "Aço", "'=SOMA(A1)", "Cobre"]);

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    await user.click(screen.getByRole("button", { name: "Baixar contas" }));
    const again = await screen.findByRole("dialog");
    expect(within(again).getByRole("radio", { name: "CSV" })).toBeChecked();
    expect(within(again).getByText("1 de 5")).toBeInTheDocument();
  });

  it("avisa quando passou do máximo", async () => {
    captureFiles();
    const user = userEvent.setup();
    const many: SheetExport<number> = {
      fileName: "muitas",
      title: "Muitas",
      columns: [{ header: "Número", value: (row) => row, kind: "integer" }],
      scopes: [{ id: "all", label: "Tudo", sources: source(numbers(1, 20_001)), pageSize: 5000 }],
    };
    localStorage.setItem(
      "foundation:planilha:muitas",
      JSON.stringify({ format: "csv", columns: {}, groupBy: null }),
    );
    renderScreen(<ExportButton items="contas" load={async () => many} />);
    await user.click(await screen.findByRole("button", { name: "Baixar contas" }));
    await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Baixar" }));
    await waitFor(() =>
      expect(notifyWarning).toHaveBeenCalledWith(
        "Foram as primeiras 20.000 contas. Escolha um período ou use um filtro para levar o resto.",
      ),
    );
  });
});
