// O PDF: a tabela pronta para o papel, pela janela de impressão do navegador ("Salvar como PDF"). É o mesmo
// caminho do leitor de PDF da ui: vale com o CSP dos apps e no celular, e não pede biblioteca nenhuma.
import { displayText, isDateKind, isNumberKind, type SheetColumn } from "./column";
import { columnTotals, type SheetDocument } from "./document";
import { PAPER } from "./paper";

/** Acima disto a janela de impressão demora demais e ninguém lê: é caso de Excel. */
export const MAX_PRINT_ROWS = 2000;

const HOST = "data-sheet-print";

const fontSize = (columns: number) => (columns > 12 ? 6.5 : columns > 8 ? 7.5 : 9);

/** Papel é sempre claro, deitado e com a letra menor quando há muitas colunas. */
const printStyle = (columns: number) => `
  [${HOST}] { display: none; }
  @media print {
    @page { size: A4 ${columns > 6 ? "landscape" : "portrait"}; margin: 12mm 10mm; }
    html, body { margin: 0 !important; padding: 0 !important; height: auto !important; overflow: visible !important; background: #fff !important; }
    body > *:not([${HOST}]) { display: none !important; }
    [${HOST}] { display: block; color: #${PAPER.text}; font: ${fontSize(columns)}pt/1.35 Rubik, Arial, sans-serif; }
    [${HOST}] h1 { margin: 0 0 2mm; font-size: 15pt; font-weight: 600; color: #${PAPER.brand}; }
    [${HOST}] p { margin: 0 0 4mm; font-size: 8pt; color: #${PAPER.muted}; }
    [${HOST}] table { width: 100%; border-collapse: collapse; }
    [${HOST}] thead { display: table-header-group; }
    [${HOST}] th { padding: 1.5mm; text-align: left; vertical-align: bottom; font-weight: 600; color: #${PAPER.onBrand}; background: #${PAPER.brand}; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
    [${HOST}] td { padding: 1.2mm 1.5mm; vertical-align: top; border-bottom: 0.2mm solid #${PAPER.line}; overflow-wrap: break-word; }
    [${HOST}] tr { break-inside: avoid; }
    [${HOST}] .number { text-align: right; white-space: nowrap; }
    [${HOST}] .date { white-space: nowrap; }
    [${HOST}] .total td { font-weight: 600; border-top: 0.5mm solid #${PAPER.brand}; border-bottom: 0; }
  }`;

function element<Tag extends keyof HTMLElementTagNameMap>(tag: Tag, text = "", className = "") {
  const node = document.createElement(tag);
  // Sempre como texto: o que se imprime foi escrito por gente, e aqui não vira HTML.
  if (text) node.textContent = text;
  if (className) node.className = className;
  return node;
}

const cellClass = <T>({ kind }: SheetColumn<T>) =>
  isNumberKind(kind) ? "number" : isDateKind(kind) ? "date" : "";

// O título do cabeçalho quebra linha mesmo em coluna de número ou data.
const headerCell = <T>(column: SheetColumn<T>) => {
  const cell = element("th", column.header, cellClass(column));
  cell.style.whiteSpace = "normal";
  return cell;
};

/** A folha montada, ainda fora da página. */
export function printSheetElement<T>({ title, columns, rows, about }: SheetDocument<T>): HTMLElement {
  const host = element("div");
  host.setAttribute(HOST, "");
  host.setAttribute("aria-hidden", "true");

  const table = element("table");
  const head = element("tr");
  head.append(...columns.map(headerCell));
  table.createTHead().append(head);

  const body = table.createTBody();
  for (const row of rows) {
    const line = element("tr");
    line.append(
      ...columns.map((column) =>
        element("td", displayText(column.value(row), column.kind), cellClass(column)),
      ),
    );
    body.append(line);
  }

  // No fim do corpo, e não num rodapé, que o navegador repetiria em toda página.
  const { totals, labelAt, visible } = columnTotals(columns, rows);
  if (visible) {
    const line = element("tr", "", "total");
    line.append(
      ...columns.map((column, index) =>
        element(
          "td",
          index === labelAt ? "Total" : displayText(totals[index], column.kind),
          cellClass(column),
        ),
      ),
    );
    body.append(line);
  }

  host.append(
    element("style", printStyle(columns.length)),
    element("h1", title),
    element("p", about.map(({ label, value }) => `${label}: ${value}`).join("  ·  ")),
    table,
  );
  return host;
}

/** Abre a janela de impressão só com a tabela. O título da página vira o nome sugerido do PDF. */
export function printSheet<T>(sheet: SheetDocument<T>, fileName: string) {
  document.querySelectorAll(`[${HOST}]`).forEach((old) => old.remove());
  const host = printSheetElement(sheet);
  document.body.append(host);
  const pageTitle = document.title;
  document.title = fileName;
  window.addEventListener(
    "afterprint",
    () => {
      document.title = pageTitle;
      host.remove();
    },
    { once: true },
  );
  window.print();
}
