import { ArrowRightIcon, ChevronRightIcon } from "lucide-react";
import { useMemo, type ReactNode } from "react";
import { cn } from "@foundation/ui/lib/utils";
import { changeView, type AuditChangeView } from "@foundation/app-shell/audit/model";
import type { AuditDictionary, AuditEntry, AuditOperation } from "@foundation/app-shell/audit/types";

/** Acima disto, os campos de um registro que nasceu ficam recolhidos: o retrato é longo. */
const openFields = 6;

/**
 * Os campos de uma linha. O que mudou aparece aberto (é o que a pessoa veio ver); o retrato de quem
 * nasceu ou saiu fica recolhido quando é longo, e sempre no que pertence ao registro. O campo que só
 * acompanhou os outros (`isConsequence`) vem recolhido depois deles.
 */
export function AuditChanges({
  entry,
  dictionary,
  part = false,
  named,
}: {
  entry: AuditEntry;
  dictionary: AuditDictionary;
  part?: boolean;
  /** O nome já escrito na linha, quando é de algo que pertence ao registro. */
  named?: string | undefined;
}) {
  const changes = useMemo(
    () =>
      entry.changes
        .map((change) => changeView(entry, change, dictionary))
        // O campo que só repete o nome já escrito na linha (o nome do arquivo que entrou) não volta.
        .filter(
          (change) =>
            !named || entry.operation === "Updated" || (change.before !== named && change.after !== named),
        ),
    [entry, dictionary, named],
  );
  if (changes.length === 0) {
    return null;
  }
  if (entry.operation === "Updated") {
    const followed = changes.filter((change) => dictionary.isConsequence?.(change.field, entry));
    // Se nada foi decidido nesta linha, a consequência é o assunto: fica à vista.
    if (followed.length === 0 || followed.length === changes.length) {
      return <ChangeList changes={changes} operation={entry.operation} />;
    }
    return (
      <div className="grid min-w-0 gap-1.5">
        <ChangeList
          changes={changes.filter((change) => !followed.includes(change))}
          operation={entry.operation}
        />
        <FieldsDisclosure
          title={
            followed.length === 1
              ? "E 1 campo que mudou junto"
              : `E ${followed.length} campos que mudaram junto`
          }
        >
          <ChangeList changes={followed} operation={entry.operation} />
        </FieldsDisclosure>
      </div>
    );
  }
  const list = <ChangeList changes={changes} operation={entry.operation} />;
  if (!part && entry.operation === "Created" && changes.length <= openFields) {
    return list;
  }
  return (
    <FieldsDisclosure
      title={
        entry.operation === "Deleted"
          ? "Ver o que havia"
          : changes.length === 1
            ? "Ver o campo"
            : `Ver os ${changes.length} campos`
      }
    >
      {list}
    </FieldsDisclosure>
  );
}

function ChangeList({ changes, operation }: { changes: AuditChangeView[]; operation: AuditOperation }) {
  return (
    <dl className="grid min-w-0 gap-x-4 gap-y-1.5 rounded-lg bg-muted/50 px-3 py-2.5 text-sm @md/audit:grid-cols-[minmax(6rem,auto)_1fr]">
      {changes.map((change) => (
        <ChangeLine key={change.field} change={change} operation={operation} />
      ))}
    </dl>
  );
}

/** Campos a um clique, com a frase que diz quantos são. */
function FieldsDisclosure({ title, children }: { title: string; children: ReactNode }) {
  return (
    <details className="group/fields min-w-0 text-sm">
      <summary className="flex w-fit cursor-pointer list-none items-center gap-1 rounded text-xs text-muted-foreground hover:text-foreground [&::-webkit-details-marker]:hidden">
        <ChevronRightIcon className="size-3.5 transition-transform group-open/fields:rotate-90" />
        {title}
      </summary>
      <div className="mt-1.5">{children}</div>
    </details>
  );
}

/**
 * O valor de um campo. Quando ele aponta para outro registro, a pessoa lê o nome; o id fica fora da linha,
 * à mão de quem precisar (o suporte, uma conferência) ao passar o mouse ou pelo leitor de tela.
 */
function Value({ text, id, className }: { text: string; id: string | undefined; className: string }) {
  return (
    <span className={className} title={id ? `Identificador: ${id}` : undefined}>
      {text}
    </span>
  );
}

/** Um texto comprido: as primeiras linhas à vista e o resto a um clique, sem perder nada. */
function LongText({ title, text, tone }: { title: string; text: string; tone: "old" | "new" }) {
  return (
    <details className="group/text min-w-0 rounded-md bg-card px-2.5 py-2 shadow-xs">
      <summary className="cursor-pointer list-none [&::-webkit-details-marker]:hidden">
        <span className="flex items-center justify-between gap-2 text-xs text-muted-foreground">
          <span className="font-medium">{title}</span>
          <span className="group-open/text:hidden">Ver tudo</span>
          <span className="hidden group-open/text:inline">Recolher</span>
        </span>
        <span
          className={cn(
            "mt-1 line-clamp-3 whitespace-pre-wrap group-open/text:hidden",
            tone === "old" && "text-muted-foreground",
          )}
        >
          {text}
        </span>
      </summary>
      <p className={cn("mt-1 whitespace-pre-wrap", tone === "old" && "text-muted-foreground")}>{text}</p>
    </details>
  );
}

/** Acima disto, as linhas de uma lista ficam a um clique: a tabela de um app tem dezenas. */
const openRows = 6;

/**
 * Uma lista que mudou: o que saiu (riscado) e o que entrou, uma linha por item. No retrato de quem nasceu
 * ou saiu não há comparação, só as linhas.
 */
function ListChange({ change, operation }: { change: AuditChangeView; operation: AuditOperation }) {
  const { removed, added } = change.list ?? { removed: [], added: [] };
  const compared = operation === "Updated";
  const rows = [
    ...removed.map((text) => ({ text, old: true })),
    ...added.map((text) => ({ text, old: false })),
  ];
  const line = (row: (typeof rows)[number], index: number) => (
    <li key={index} className="flex min-w-0 gap-1.5">
      {compared ? (
        <span aria-hidden="true" className="w-3 shrink-0 text-center text-muted-foreground">
          {row.old ? "−" : "+"}
        </span>
      ) : null}
      <span
        className={cn(
          "min-w-0 whitespace-pre-wrap",
          row.old ? "text-muted-foreground" : compared && "font-medium",
          row.old && compared && "line-through",
        )}
      >
        {compared ? <span className="sr-only">{row.old ? "saiu: " : "entrou: "}</span> : null}
        {row.text}
      </span>
    </li>
  );
  return (
    <div className="grid min-w-0 gap-1 @md/audit:col-span-2">
      <dt className="text-xs leading-5 font-medium text-muted-foreground">
        {change.label}
        {compared && rows.length > 0 ? (
          <span className="font-normal">
            {" · "}
            {[
              removed.length > 0 ? `${removed.length} ${removed.length === 1 ? "saiu" : "saíram"}` : null,
              added.length > 0 ? `${added.length} ${added.length === 1 ? "entrou" : "entraram"}` : null,
            ]
              .filter(Boolean)
              .join(", ")}
          </span>
        ) : null}
      </dt>
      <dd className="min-w-0 wrap-anywhere">
        {rows.length === 0 ? (
          <span className="text-muted-foreground">{compared ? "mudou só a ordem" : "—"}</span>
        ) : (
          <>
            <ul className="grid gap-0.5">{rows.slice(0, openRows).map(line)}</ul>
            {rows.length > openRows ? (
              <details className="group/rows">
                <summary className="mt-1 w-fit cursor-pointer list-none rounded text-xs text-muted-foreground hover:text-foreground [&::-webkit-details-marker]:hidden">
                  <span className="group-open/rows:hidden">Ver as {rows.length} linhas</span>
                  <span className="hidden group-open/rows:inline">Recolher</span>
                </summary>
                <ul className="mt-0.5 grid gap-0.5">
                  {rows.slice(openRows).map((row, index) => line(row, index + openRows))}
                </ul>
              </details>
            ) : null}
          </>
        )}
      </dd>
    </div>
  );
}

function ChangeLine({ change, operation }: { change: AuditChangeView; operation: AuditOperation }) {
  if (change.list) {
    return <ListChange change={change} operation={operation} />;
  }
  if (change.long && !change.masked) {
    return (
      <div className="grid min-w-0 gap-1.5 @md/audit:col-span-2">
        <dt className="text-xs leading-5 font-medium text-muted-foreground">
          {change.label}
          {change.truncated ? " (texto cortado)" : null}
        </dt>
        <dd className="grid min-w-0 gap-1.5 wrap-anywhere">
          {operation !== "Created" && change.before !== "—" ? (
            <LongText
              title={operation === "Updated" ? "Antes" : "Como era"}
              text={change.before}
              tone="old"
            />
          ) : null}
          {operation !== "Deleted" && change.after !== "—" ? (
            <LongText title={operation === "Updated" ? "Depois" : "Texto"} text={change.after} tone="new" />
          ) : null}
        </dd>
      </div>
    );
  }
  return (
    <div className="contents">
      <dt className="text-xs leading-5 font-medium text-muted-foreground">{change.label}</dt>
      <dd className="flex min-w-0 flex-wrap items-baseline gap-x-2 gap-y-0.5 wrap-anywhere">
        {change.masked ? (
          <span className="text-muted-foreground italic">alterado (valor protegido)</span>
        ) : operation === "Created" ? (
          <Value text={change.after} id={change.afterId} className="line-clamp-6 whitespace-pre-wrap" />
        ) : operation === "Deleted" ? (
          <Value
            text={change.before}
            id={change.beforeId}
            className="line-clamp-6 whitespace-pre-wrap text-muted-foreground"
          />
        ) : (
          <>
            <span
              className="line-clamp-6 whitespace-pre-wrap text-muted-foreground line-through"
              title={change.beforeId ? `Identificador: ${change.beforeId}` : undefined}
            >
              <span className="sr-only">antes: </span>
              {change.before}
            </span>
            <ArrowRightIcon
              aria-hidden="true"
              className="size-3 shrink-0 self-center text-muted-foreground"
            />
            <span
              className="line-clamp-6 font-medium whitespace-pre-wrap"
              title={change.afterId ? `Identificador: ${change.afterId}` : undefined}
            >
              <span className="sr-only">depois: </span>
              {change.after}
            </span>
          </>
        )}
        {change.truncated ? <span className="text-xs text-muted-foreground">(texto cortado)</span> : null}
      </dd>
    </div>
  );
}
