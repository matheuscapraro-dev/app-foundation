import { DownloadIcon, PrinterIcon } from "lucide-react";
import { use, useEffect, useId, useRef, useState } from "react";
import { Button } from "@foundation/ui/components/button";
import { Checkbox } from "@foundation/ui/components/checkbox";
import { Field, FieldDescription, FieldLabel, FieldTitle } from "@foundation/ui/components/field";
import { DateRangePicker, type DateRangeValue } from "@foundation/ui/composed/date-range-picker";
import { OptionList } from "@foundation/ui/composed/option-list";
import {
  ResponsiveDialog,
  ResponsiveDialogClose,
  ResponsiveDialogFooter,
} from "@foundation/ui/composed/responsive-dialog";
import { SegmentedControl } from "@foundation/ui/composed/segmented-control";
import { SelectBox } from "@foundation/ui/composed/select-box";
import { MeContext } from "@foundation/app-shell/identity/session";
import { notifyError, notifySuccess, notifyWarning } from "@foundation/app-shell/lib/notify";
import { readChoices, saveChoices } from "./choices";
import { isDateKind, type SheetColumn } from "./column";
import { MAX_PRINT_ROWS } from "./print";
import { runExport, type SheetOutcome } from "./run";
import type { SheetExport, SheetFormat } from "./sheet";

export type ExportDialogProps = {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  sheet: SheetExport<unknown>;
  /** O que se baixa, no plural ("contas"). */
  items: string;
};

const count = new Intl.NumberFormat("pt-BR");

const FORMATS: readonly { value: SheetFormat; label: string }[] = [
  { value: "xlsx", label: "Excel" },
  { value: "pdf", label: "PDF" },
  { value: "csv", label: "CSV" },
];

const FORMAT_HINT: Record<SheetFormat, string> = {
  xlsx: "Com formatação, filtro em cada coluna e total dos valores.",
  pdf: `Abre a impressão: escolha "Salvar como PDF" ou a impressora. Até ${count.format(MAX_PRINT_ROWS)} linhas.`,
  csv: "Texto simples, para levar a outro sistema.",
};

/**
 * A janela de download: o que entra, o formato, o período, as colunas e as abas. Lembra o formato, as
 * colunas e as abas da última vez. Fechar no meio cancela a busca.
 */
export function ExportDialog({ open, onOpenChange, sheet, items }: ExportDialogProps) {
  return (
    <ResponsiveDialog open={open} onOpenChange={onOpenChange} title={`Baixar ${items}`} size="lg">
      {/* Só existe com a janela aberta: cada abertura parte do que está guardado. */}
      <ExportForm sheet={sheet} items={items} onDone={() => onOpenChange(false)} />
    </ResponsiveDialog>
  );
}

function ExportForm({
  sheet,
  items,
  onDone,
}: Pick<ExportDialogProps, "sheet" | "items"> & { onDone: () => void }) {
  const me = use(MeContext);
  const id = useId();
  const dateColumns = sheet.columns.filter((column) => isDateKind(column.kind));
  const groupable = sheet.columns.filter((column) => column.groupable);

  const [scopeId, setScopeId] = useState(sheet.scopes[0].id);
  const [choices, setChoices] = useState(() => readChoices(sheet.fileName));
  const [periodHeader, setPeriodHeader] = useState(sheet.period ?? dateColumns[0]?.header ?? null);
  const [period, setPeriod] = useState<DateRangeValue>({});
  /** Quantas linhas já vieram; nulo com a janela parada. */
  const [read, setRead] = useState<number | null>(null);
  const running = useRef<AbortController | null>(null);

  // Fechou a janela no meio: para de buscar e não baixa nada.
  useEffect(() => () => running.current?.abort(), []);

  const busy = read !== null;
  const { format } = choices;
  const scope = sheet.scopes.find((option) => option.id === scopeId) ?? sheet.scopes[0];
  const isChosen = (column: SheetColumn<unknown>) => choices.columns[column.header] ?? !column.optional;
  const chosen = sheet.columns.filter(isChosen);
  const groupBy = groupable.find((column) => column.header === choices.groupBy) ?? null;

  const toggle = (changed: readonly SheetColumn<unknown>[], checked: boolean) =>
    setChoices((current) => {
      const columns = { ...current.columns };
      for (const column of changed) {
        // Voltou ao padrão da tela: não há o que guardar.
        if (checked === !column.optional) delete columns[column.header];
        else columns[column.header] = checked;
      }
      return { ...current, columns };
    });

  const run = async () => {
    const controller = new AbortController();
    running.current = controller;
    setRead(0);
    try {
      const periodColumn = dateColumns.find((column) => column.header === periodHeader);
      const outcome = await runExport({
        sheet,
        scope,
        format,
        columns: chosen,
        period: periodColumn ? { column: periodColumn, ...period } : null,
        groupBy: format === "xlsx" ? groupBy : null,
        author: me ? { name: me.name, company: me.tenant?.name } : null,
        onProgress: setRead,
        signal: controller.signal,
      });
      saveChoices(sheet.fileName, choices);
      announce(outcome, items, format);
      onDone();
    } catch (error) {
      if (!controller.signal.aborted) notifyError(error);
    } finally {
      setRead(null);
    }
  };

  return (
    <form
      className="grid min-w-0 gap-5"
      onSubmit={(event) => {
        event.preventDefault();
        // A janela mora num portal, mas o React sobe o evento até um formulário da tela.
        event.stopPropagation();
        if (!busy && chosen.length > 0) void run();
      }}
    >
      <fieldset disabled={busy} className="grid min-w-0 gap-5">
        <legend className="sr-only">Opções do arquivo</legend>
        {sheet.scopes.length > 1 ? (
          <OptionList
            label="O que baixar"
            value={scope.id}
            onValueChange={setScopeId}
            options={sheet.scopes.map((option) => ({
              value: option.id,
              label: option.label,
              description: option.description,
              badge: option.count === undefined ? undefined : count.format(option.count),
            }))}
          />
        ) : null}

        <Field>
          <FieldTitle>Formato</FieldTitle>
          <SegmentedControl
            stretch
            label="Formato"
            value={format}
            onValueChange={(next) => setChoices((current) => ({ ...current, format: next }))}
            options={FORMATS}
          />
          <FieldDescription>{FORMAT_HINT[format]}</FieldDescription>
        </Field>

        {dateColumns.length > 0 ? (
          <Field>
            <FieldLabel htmlFor={`${id}-period`}>Período</FieldLabel>
            <div className="grid gap-2 sm:grid-cols-2">
              <SelectBox
                aria-label="Data do período"
                options={dateColumns.map((column) => ({ value: column.header, label: column.header }))}
                value={periodHeader}
                onValueChange={setPeriodHeader}
              />
              <DateRangePicker
                id={`${id}-period`}
                value={period}
                onChange={setPeriod}
                placeholder="Qualquer data"
                clearable
              />
            </div>
          </Field>
        ) : null}

        {format === "xlsx" && groupable.length > 0 ? (
          <Field>
            <FieldLabel htmlFor={`${id}-group`}>Abas</FieldLabel>
            <SelectBox
              id={`${id}-group`}
              options={groupable.map((column) => ({
                value: column.header,
                label: `Separar por ${column.header.toLocaleLowerCase("pt-BR")}`,
              }))}
              value={groupBy?.header ?? null}
              onValueChange={(next) => setChoices((current) => ({ ...current, groupBy: next }))}
              placeholder="Tudo numa aba só"
              clearable
            />
          </Field>
        ) : null}

        <fieldset className="grid min-w-0 gap-2">
          <legend className="sr-only">Colunas</legend>
          <div className="flex flex-wrap items-center gap-x-2">
            <span aria-hidden="true" className="text-sm font-medium">
              Colunas
            </span>
            <span className="text-sm text-muted-foreground">
              {chosen.length} de {sheet.columns.length}
            </span>
            <div className="ml-auto flex">
              <Button type="button" variant="ghost" size="sm" onClick={() => toggle(sheet.columns, true)}>
                Todas
              </Button>
              <Button type="button" variant="ghost" size="sm" onClick={() => toggle(sheet.columns, false)}>
                Nenhuma
              </Button>
            </div>
          </div>
          <div className="grid max-h-52 gap-x-4 overflow-y-auto rounded-lg border bg-card p-2 sm:grid-cols-2">
            {sheet.columns.map((column) => (
              <label
                key={column.header}
                className="flex min-h-8 min-w-0 cursor-pointer items-center gap-2 rounded-md px-1.5 text-sm hover:bg-muted pointer-coarse:min-h-11"
              >
                <Checkbox checked={isChosen(column)} onCheckedChange={(next) => toggle([column], next)} />
                <span className="min-w-0 truncate">{column.header}</span>
              </label>
            ))}
          </div>
          {chosen.length === 0 ? (
            <p role="alert" className="text-sm text-destructive">
              Escolha ao menos uma coluna.
            </p>
          ) : null}
        </fieldset>
      </fieldset>

      <ResponsiveDialogFooter>
        <ResponsiveDialogClose>Cancelar</ResponsiveDialogClose>
        <Button type="submit" disabled={busy || chosen.length === 0} aria-busy={busy}>
          {format === "pdf" ? (
            <PrinterIcon data-icon="inline-start" />
          ) : (
            <DownloadIcon data-icon="inline-start" />
          )}
          {read === null ? (format === "pdf" ? "Abrir impressão" : "Baixar") : progressText(read)}
        </Button>
      </ResponsiveDialogFooter>
    </form>
  );
}

const progressText = (read: number) => (read === 0 ? "Buscando…" : `${count.format(read)} linhas lidas…`);

function announce({ count: rows, truncated, max }: SheetOutcome, items: string, format: SheetFormat) {
  if (truncated) {
    notifyWarning(
      `Foram as primeiras ${count.format(max)} ${items}. Escolha um período ou use um filtro para levar o resto.`,
    );
  } else if (format !== "pdf") {
    notifySuccess(
      rows === 1 ? "Arquivo com 1 linha baixado." : `Arquivo com ${count.format(rows)} linhas baixado.`,
    );
  }
}
