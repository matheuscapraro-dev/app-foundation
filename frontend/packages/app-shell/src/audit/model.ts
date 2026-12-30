// As regras de leitura da trilha: os nomes, o formato dos valores e a frase de cada linha. Sem React,
// para provar sem tela.
import {
  actorKinds,
  ecosystem,
  sharedEntities,
  sharedFields,
  sharedValues,
} from "@foundation/app-shell/audit/known-names";
import type {
  AuditActor,
  AuditChange,
  AuditDictionary,
  AuditEntry,
  AuditFact,
} from "@foundation/app-shell/audit/types";

function originName(origin: string, dictionary: AuditDictionary): string {
  return dictionary.origins?.[origin] ?? ecosystem[origin] ?? origin;
}

/** Tipos em que a origem é quem fez (o agente, o outro app) e a pessoa, se há, é quem pediu. */
const actsForSomeone = new Set(["agent", "integration"]);

/**
 * O nome de quem fez. O agente e o outro app aparecem pelo nome deles, com quem pediu ("Assistente, a pedido
 * de Ana"); o sistema, com a pessoa cuja ação levou àquilo ("Automático, após ação de Ana"); os demais
 * que não são pessoa, com o tipo ("Assistente · Agente"). A rotina do app aparece pelo nome dela ("Limpeza de arquivos").
 */
export function actorLabel(actor: AuditActor, dictionary: AuditDictionary = {}): string {
  const kind = actorKinds[actor.kind];
  if (!kind) {
    return actor.name ?? "Pessoa removida";
  }
  if (actsForSomeone.has(actor.kind) && actor.origin) {
    const origin = originName(actor.origin, dictionary);
    return actor.name ? `${origin}, a pedido de ${actor.name}` : origin;
  }
  if (actor.kind === "automation" && actor.origin) {
    return originName(actor.origin, dictionary);
  }
  // O sistema reagindo ao que alguém fez: ninguém pediu a consequência, mas a trilha sabe a causa.
  if (actor.kind === "system" && actor.name) {
    return `Automático, após ação de ${actor.name}`;
  }
  return actor.name ? `${actor.name} · ${kind}` : kind;
}

/** O que vai ao lado da hora: o tipo, quando o nome já disse a origem; a origem, nos demais. */
export function actorNote(actor: AuditActor): string | null {
  const originIsName = actsForSomeone.has(actor.kind) || actor.kind === "automation";
  if (originIsName && actor.origin) {
    return actorKinds[actor.kind] ?? null;
  }
  return actor.origin;
}

export function entityLabel(type: string, dictionary: AuditDictionary): string {
  return dictionary.entities?.[type] ?? sharedEntities[type] ?? type;
}

/** A tradução exata de um nome, a do app antes da comum: a do tipo (`tipo.campo`) vence a geral (`campo`). */
function knownField(entry: AuditEntry, name: string, dictionary: AuditDictionary): string | undefined {
  const ofType = `${entry.entityType}.${name}`;
  return (
    dictionary.fields?.[ofType] ?? dictionary.fields?.[name] ?? sharedFields[ofType] ?? sharedFields[name]
  );
}

/**
 * O nome do campo: `tipo.campo` vence `campo`; sem tradução, o nome técnico. O campo de dentro de um
 * valor composto vem pelo caminho (`Book.OptionSets.Laser`): vale o maior trecho que o app traduziu, e o
 * resto segue parte a parte ("Parâmetros › Laser").
 */
export function fieldLabel(entry: AuditEntry, field: string, dictionary: AuditDictionary): string {
  const known = (name: string) => knownField(entry, name, dictionary);
  const whole = known(field);
  if (whole || !field.includes(".")) {
    return whole ?? field;
  }
  const parts = field.split(".");
  for (let size = parts.length - 1; size > 0; size--) {
    const prefix = known(parts.slice(0, size).join("."));
    if (prefix) {
      return [prefix, ...parts.slice(size).map((part) => known(part) ?? part)].join(" › ");
    }
  }
  return parts.map((part) => known(part) ?? part).join(" › ");
}

export const verbs = {
  Created: "criou",
  Updated: "alterou",
  Deleted: "excluiu",
  Restored: "restaurou",
} as const;

const isoDate = /^\d{4}-\d{2}-\d{2}(T[\d:.]+(Z|[+-]\d{2}:\d{2})?)?$/;
const dateFormat = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeZone: "UTC" });
const dateTimeFormat = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" });
const numberFormat = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 6 });

/** Um valor como a pessoa lê: vazio vira travessão; data, número e sim/não no formato do Brasil. */
export function formatValue(value: unknown): string {
  if (value === null || value === undefined || value === "") {
    return "—";
  }
  if (typeof value === "boolean") {
    return value ? "Sim" : "Não";
  }
  if (typeof value === "number") {
    return numberFormat.format(value);
  }
  if (typeof value === "string") {
    if (isoDate.test(value)) {
      const date = new Date(value);
      if (!Number.isNaN(date.getTime())) {
        return value.includes("T") ? dateTimeFormat.format(date) : dateFormat.format(date);
      }
    }
    return value;
  }
  if (Array.isArray(value)) {
    return value.length === 0 ? "—" : value.map(formatValue).join(", ");
  }
  // A linha de uma lista ou um valor composto: os campos lado a lado.
  return Object.entries(value as Record<string, unknown>)
    .filter(([, item]) => item !== null && item !== "")
    .map(([key, item]) => `${key}: ${formatValue(item)}`)
    .join(" · ");
}

const idShape = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** O valor é o id de um registro: a pessoa não o reconhece, e ele nunca é o texto principal. */
export const isRecordId = (value: unknown): value is string =>
  typeof value === "string" && idShape.test(value);

/** Acima disto, o texto ganha o próprio bloco, com o antes e o depois um sob o outro. */
const longText = 160;

/** Uma informação que a ação guardou, com o nome e o valor como a pessoa lê. */
export type AuditDetailView = { name: string; text: string };

/**
 * O que uma ação guardou para entender depois (quantos itens, para quem). O nome sai do dicionário, com a
 * primeira letra maiúscula ou não. Vazio e id de registro ficam de fora: não dizem nada a quem lê.
 */
export function detailViews(entry: AuditEntry, dictionary: AuditDictionary): AuditDetailView[] {
  const { details } = entry;
  if (!details || typeof details !== "object" || Array.isArray(details)) {
    return [];
  }
  return Object.entries(details).flatMap(([key, value]) => {
    if (value === null || value === "" || isRecordId(value)) {
      return [];
    }
    const field = knownField(entry, key, dictionary) ? key : `${key.charAt(0).toUpperCase()}${key.slice(1)}`;
    return [
      {
        name: knownField(entry, field, dictionary) ?? key,
        text: dictionary.value?.(field, value, entry) ?? formatValue(value),
      },
    ];
  });
}

/** Um dado de quem dá nome ao registro, pronto para a tela; `full` é o valor inteiro, quando `text` o encurta. */
export type AuditFactView = { field: string; text: string; full?: string };

const byteUnits = ["B", "kB", "MB", "GB"];

/** Um tamanho de arquivo como a pessoa lê: `2,5 MB`. */
export function formatBytes(bytes: number): string {
  let size = bytes;
  let unit = 0;
  while (size >= 1024 && unit < byteUnits.length - 1) {
    size /= 1024;
    unit += 1;
  }
  return `${size.toLocaleString("pt-BR", { maximumFractionDigits: unit === 0 ? 0 : 1 })} ${byteUnits[unit]}`;
}

const hashShape = /^[0-9a-f]{40,}$/i;

/**
 * O que a linha conta de quem dá nome ao registro. A assinatura vai encurtada: serve para comparar dois arquivos, e
 * inteira ela empurraria o resto da linha.
 */
export function factViews(entry: AuditEntry, dictionary: AuditDictionary): AuditFactView[] {
  return (entry.entityFacts ?? []).map(({ entityType, field, value }: AuditFact) => {
    const own = dictionary.value?.(field, value, { ...entry, entityType });
    if (own !== undefined) {
      return { field, text: own };
    }
    if (typeof value === "number" && /Size$|Bytes$/.test(field)) {
      return { field, text: formatBytes(value) };
    }
    return typeof value === "string" && hashShape.test(value)
      ? { field, text: `assinatura ${value.slice(0, 8)}`, full: value }
      : { field, text: formatValue(value) };
  });
}

export type AuditChangeView = {
  field: string;
  label: string;
  before: string;
  after: string;
  /** O id por trás do nome, quando o valor aponta para outro registro: fica em segundo plano. */
  beforeId?: string;
  afterId?: string;
  /** Texto comprido (uma nota, uma descrição): antes e depois em blocos, com o texto inteiro à mão. */
  long: boolean;
  /** O campo é uma lista: o que saiu e o que entrou, linha a linha (o que ficou igual não se repete). */
  list?: { removed: string[]; added: string[] };
  masked: boolean;
  truncated: boolean;
};

const capital = (text: string) => text.charAt(0).toUpperCase() + text.slice(1);

/**
 * O valor nas palavras do app. Dentro de uma lista aberta pelo nome do item (`Itens.Eixo.Preco`), o nome do
 * meio é dado: o app traduz pela coluna (`Itens.Preco`), a mesma que vale para a lista inteira.
 */
function appValue(
  entry: AuditEntry,
  field: string,
  value: unknown,
  dictionary: AuditDictionary,
): string | undefined {
  const own = dictionary.value?.(field, value, entry);
  const parts = field.split(".");
  return (
    own ??
    (parts.length > 2 ? dictionary.value?.(`${parts[0]}.${parts.at(-1)}`, value, entry) : undefined) ??
    (typeof value === "string" ? sharedValues[`${entry.entityType}.${field}`]?.[value] : undefined)
  );
}

/**
 * Uma linha de uma lista, ou um valor composto, como a pessoa lê: o app decide ou, sem ele, as colunas lado a
 * lado, pelo nome. Coluna vazia não aparece, nem a que só guarda o id de outro registro.
 */
function rowText(entry: AuditEntry, field: string, row: unknown, dictionary: AuditDictionary): string {
  const custom = appValue(entry, field, row, dictionary);
  if (custom !== undefined) {
    return custom;
  }
  if (Array.isArray(row)) {
    return row.map((item) => rowText(entry, field, item, dictionary)).join(", ") || "—";
  }
  if (row === null || typeof row !== "object") {
    return formatValue(row);
  }
  return Object.entries(row as Record<string, unknown>)
    .filter(([, item]) => !isBlank(item) && !isIdOnly(item))
    .map(([key, item]) => {
      // A coluna leva só o próprio nome: o da lista já está no título do campo.
      const name = `${field}.${capital(key)}`;
      const label = knownField(entry, name, dictionary) ?? knownField(entry, capital(key), dictionary) ?? key;
      return `${label}: ${rowText(entry, name, item, dictionary)}`;
    })
    .join(" · ");
}

const isBlank = (value: unknown) =>
  value === null || value === "" || value === false || (Array.isArray(value) && value.length === 0);

const isIdOnly = (value: unknown) =>
  isRecordId(value) || (Array.isArray(value) && value.length > 0 && value.every(isRecordId));

/**
 * O que saiu e o que entrou numa lista. A linha que mudou aparece nos dois lados (a de antes e a de
 * depois); a que ficou igual não aparece, e a ordem não conta.
 */
function listDiff(
  entry: AuditEntry,
  change: AuditChange,
  dictionary: AuditDictionary,
): { removed: string[]; added: string[] } {
  const rows = (value: unknown) => (Array.isArray(value) ? (value as unknown[]) : []);
  const keys = (items: unknown[]) => items.map((item) => JSON.stringify(item));
  const [before, after] = [rows(change.before), rows(change.after)];
  const left = new Map<string, number>();
  for (const key of keys(after)) {
    left.set(key, (left.get(key) ?? 0) + 1);
  }
  const removed: unknown[] = [];
  for (const [index, key] of keys(before).entries()) {
    const count = left.get(key) ?? 0;
    if (count > 0) {
      left.set(key, count - 1);
    } else {
      removed.push(before[index]);
    }
  }
  const added = after.filter((item) => {
    const key = JSON.stringify(item);
    const count = left.get(key) ?? 0;
    left.set(key, count - 1);
    return count > 0;
  });
  const text = (item: unknown) => rowText(entry, change.field, item, dictionary);
  return { removed: removed.map(text), added: added.map(text) };
}

/** Um campo pronto para a tela, com o nome e os valores traduzidos pelo app. */
export function changeView(
  entry: AuditEntry,
  change: AuditChange,
  dictionary: AuditDictionary,
): AuditChangeView {
  // O nome que a pessoa reconhece vem antes de tudo; um id sem nome nunca aparece cru.
  const read = (value: unknown, name: string | null | undefined) =>
    value === null || value === undefined
      ? "—"
      : (name ??
        (isRecordId(value)
          ? (appValue(entry, change.field, value, dictionary) ?? "Registro sem nome")
          : rowText(entry, change.field, value, dictionary)));
  const before = read(change.before, change.beforeLabel);
  const after = read(change.after, change.afterLabel);
  const lines = (text: string) => text.length > longText || text.split("\n").length > 3;
  const isList = !change.masked && (Array.isArray(change.before) || Array.isArray(change.after));
  return {
    field: change.field,
    label: fieldLabel(entry, change.field, dictionary),
    before,
    after,
    ...(isRecordId(change.before) ? { beforeId: change.before } : {}),
    ...(isRecordId(change.after) ? { afterId: change.after } : {}),
    long: typeof (change.after ?? change.before) === "string" && (lines(before) || lines(after)),
    ...(isList ? { list: listDiff(entry, change, dictionary) } : {}),
    masked: change.masked,
    truncated: change.truncated,
  };
}

/** O nome do registro de uma linha: o que a trilha guardou na hora ou, nas antigas, o que o app souber. */
export function recordLabel(entry: AuditEntry, dictionary: AuditDictionary): string | undefined {
  return entry.entityLabel || dictionary.recordName?.(entry) || undefined;
}

const dayFormat = new Intl.DateTimeFormat("pt-BR", { dateStyle: "long" });

/** O dia como a pessoa fala: hoje, ontem, ou a data por extenso. */
export function dayLabel(occurredAt: string, now: Date = new Date()): string {
  const date = new Date(occurredAt);
  const start = (value: Date) => new Date(value.getFullYear(), value.getMonth(), value.getDate()).getTime();
  const days = Math.round((start(now) - start(date)) / 86_400_000);
  return days === 0 ? "Hoje" : days === 1 ? "Ontem" : dayFormat.format(date);
}

/** As operações agrupadas pelo dia em que aconteceram, na ordem em que vieram. */
export function groupByDay<Item extends { occurredAt: string }>(
  items: readonly Item[],
  now: Date = new Date(),
): { day: string; items: Item[] }[] {
  const groups: { day: string; items: Item[] }[] = [];
  for (const item of items) {
    const day = dayLabel(item.occurredAt, now);
    const last = groups.at(-1);
    if (last?.day === day) {
      last.items.push(item);
    } else {
      groups.push({ day, items: [item] });
    }
  }
  return groups;
}
