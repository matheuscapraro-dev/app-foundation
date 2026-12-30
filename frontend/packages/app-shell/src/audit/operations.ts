// A trilha como a pessoa lê: operações (o que foi gravado junto), a frase de cada uma e as abas de um
// registro. Sem React: só contas sobre as linhas.
import { entityLabel, fieldLabel, verbs } from "@foundation/app-shell/audit/model";
import type { AuditActor, AuditDictionary, AuditEntry } from "@foundation/app-shell/audit/types";

/**
 * Uma operação: tudo o que foi gravado junto, por uma pessoa, num instante. É o que a pessoa fez de uma
 * vez (mudou o valor e anexou a proposta), e não uma linha por tabela.
 */
export type AuditOperationGroup = {
  id: string;
  occurredAt: string;
  actor: AuditActor;
  /** As linhas dos registros em si (a oportunidade, a conta). */
  records: AuditEntry[];
  /** As linhas do que pertence a eles (notas, arquivos), por tipo, na ordem em que apareceram. */
  parts: AuditOperationPart[];
  /** O que só acompanhou: as linhas em que nada foi decidido (ver `isConsequence` no dicionário). */
  consequences: AuditOperationPart[];
};

export type AuditOperationPart = { type: string; entries: AuditEntry[] };

const isRecord = (entry: AuditEntry) =>
  entry.entityType === entry.rootType && entry.entityId === entry.rootId;

/** A linha inteira é consequência: alterou, e só campos que mudaram porque outra coisa mudou. */
const onlyFollowed = (entry: AuditEntry, dictionary: AuditDictionary) =>
  entry.operation === "Updated" &&
  entry.changes.length > 0 &&
  entry.changes.every((change) => dictionary.isConsequence?.(change.field, entry) ?? false);

/** Por tipo, na ordem das abas do app; o que ele não listou vem depois, na ordem em que apareceu. */
function byType(entries: readonly AuditEntry[], dictionary: AuditDictionary): AuditOperationPart[] {
  const parts = new Map<string, AuditEntry[]>();
  for (const entry of entries) {
    parts.set(entry.entityType, [...(parts.get(entry.entityType) ?? []), entry]);
  }
  const tabs = dictionary.parts ?? [];
  const place = (type: string) => {
    const index = tabs.findIndex((tab) => tab.types.includes(type));
    return index < 0 ? tabs.length : index;
  };
  return [...parts]
    .map(([type, items]) => ({ type, entries: items }))
    .sort((one, other) => place(one.type) - place(other.type));
}

/**
 * As linhas juntas por gravação, na ordem em que vieram (a mais nova primeiro). Em cada uma, o que a pessoa
 * decidiu fica separado do que só acompanhou; se nada foi decidido (o prazo que o sistema refez), a
 * consequência é o assunto e fica à vista.
 */
export function groupOperations(
  entries: readonly AuditEntry[],
  dictionary: AuditDictionary = {},
): AuditOperationGroup[] {
  const batches = new Map<string, AuditEntry[]>();
  for (const entry of entries) {
    const batch = batches.get(entry.batchId);
    if (batch) {
      batch.push(entry);
    } else {
      batches.set(entry.batchId, [entry]);
    }
  }

  return [...batches].map(([id, batch]) => {
    const followed = batch.filter((entry) => onlyFollowed(entry, dictionary));
    const consequences = followed.length < batch.length ? followed : [];
    const decided = batch.filter((entry) => !consequences.includes(entry));
    return {
      id,
      occurredAt: batch[0]!.occurredAt,
      actor: batch[0]!.actor,
      records: decided.filter(isRecord),
      parts: byType(
        decided.filter((entry) => !isRecord(entry)),
        dictionary,
      ),
      consequences: byType(consequences, dictionary),
    };
  });
}

const partVerbs = {
  Created: "adicionou",
  Updated: "alterou",
  Deleted: "removeu",
  Restored: "restaurou",
} as const;

/** "Arquivos" no meio da frase: "adicionou 2 arquivos". */
const lower = (label: string) => label.charAt(0).toLowerCase() + label.slice(1);

function listed(names: string[]): string {
  return names.length <= 1 ? (names[0] ?? "") : `${names.slice(0, -1).join(", ")} e ${names.at(-1)}`;
}

/** "alterou Valor e Etapa", "alterou 5 campos", "excluiu": o que foi feito com um registro. */
export function recordSummary(entry: AuditEntry, dictionary: AuditDictionary): string {
  if (entry.operation === "Action") {
    const action = entry.action ?? "";
    return dictionary.actions?.[action] ?? action;
  }
  const verb = verbs[entry.operation];
  if (entry.operation !== "Updated" || entry.changes.length === 0) {
    return verb;
  }
  return entry.changes.length <= 2
    ? `${verb} ${listed(entry.changes.map((change) => fieldLabel(entry, change.field, dictionary)))}`
    : `${verb} ${entry.changes.length} campos`;
}

/** "adicionou 2 Arquivo · removeu Nota": o que foi feito com o que pertence ao registro. */
export function partsSummary(parts: AuditOperationGroup["parts"], dictionary: AuditDictionary): string {
  const phrases: string[] = [];
  for (const part of parts) {
    const one = lower(entityLabel(part.type, dictionary));
    const many = dictionary.parts?.find((tab) => tab.types.includes(part.type))?.label;
    for (const operation of ["Created", "Updated", "Deleted", "Restored"] as const) {
      const count = part.entries.filter((entry) => entry.operation === operation).length;
      if (count > 0) {
        phrases.push(
          count === 1
            ? `${partVerbs[operation]} ${one}`
            : `${partVerbs[operation]} ${count} ${many ? lower(many) : `× ${one}`}`,
        );
      }
    }
    for (const entry of part.entries) {
      if (entry.operation === "Action") {
        phrases.push(recordSummary(entry, dictionary));
      }
    }
  }
  return phrases.join(" · ");
}

/**
 * A frase da operação, sem o autor. Na gaveta de um registro (`target`), a linha dele não repete o
 * tipo; na tela geral, o registro vai na linha de baixo, com o nome.
 */
export function operationSummary(group: AuditOperationGroup, dictionary: AuditDictionary): string {
  if (group.records.length === 1) {
    return recordSummary(group.records[0]!, dictionary);
  }
  if (group.records.length > 1) {
    return `mexeu em ${group.records.length} registros`;
  }
  return partsSummary(group.parts, dictionary);
}

/** As iniciais de um nome, para o avatar: "Ana Souza" vira "AS". */
export function initials(name: string | null): string {
  const words = (name ?? "").trim().split(/\s+/).filter(Boolean);
  const letters = words.length > 1 ? [words[0]!, words.at(-1)!] : words;
  return letters.map((word) => word[0]!.toUpperCase()).join("");
}

export type AuditTab = { value: string; label: string; types: readonly string[]; count: number };

/**
 * As abas da gaveta de um registro, a partir do resumo: "Tudo", os dados do próprio registro e uma por
 * tipo do que pertence a ele (ou as que o app juntou em `dictionary.parts`). Só entra aba com linha.
 */
export function auditTabs(
  types: readonly { entityType: string; count: number }[],
  recordType: string,
  dictionary: AuditDictionary,
): AuditTab[] {
  const countOf = (names: readonly string[]) =>
    types.filter((type) => names.includes(type.entityType)).reduce((sum, type) => sum + type.count, 0);
  const grouped = new Set((dictionary.parts ?? []).flatMap((part) => part.types));
  const tabs: AuditTab[] = [
    { value: "all", label: "Tudo", types: [], count: types.reduce((sum, type) => sum + type.count, 0) },
    { value: recordType, label: "Dados", types: [recordType], count: countOf([recordType]) },
    ...(dictionary.parts ?? []).map((part) => ({
      value: part.types.join("+"),
      label: part.label,
      types: part.types,
      count: countOf(part.types),
    })),
    ...types
      .filter((type) => type.entityType !== recordType && !grouped.has(type.entityType))
      .map((type) => ({
        value: type.entityType,
        label: entityLabel(type.entityType, dictionary),
        types: [type.entityType],
        count: type.count,
      })),
  ];
  return tabs.filter((tab) => tab.value === "all" || tab.count > 0);
}
