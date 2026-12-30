// As regras puras das etiquetas na tela: o que vale num escopo, a ordem e a troca de uma escolha.
import { z } from "zod";
import type { LabelCatalog, LabelGroup, LabelItem } from "@foundation/app-shell/labels/types";

// Os limites espelham os do domínio (Label, LabelGroup). A API valida de novo.
export const labelName = z.string().trim().min(1, "Informe um nome.").max(40, "Use no máximo 40 caracteres.");

export const groupName = z.string().trim().min(1, "Informe um nome.").max(60, "Use no máximo 60 caracteres.");

export const SELECTION_LABELS = { Many: "Várias por registro", One: "Uma por registro (tipo)" } as const;

/** Uma seção do seletor: um grupo com as etiquetas dele, ou as soltas (grupo nulo). */
export type LabelSection = { group: LabelGroup | null; labels: LabelItem[] };

const byName = (a: { name: string }, b: { name: string }) => a.name.localeCompare(b.name, "pt-BR");

/**
 * O que dá para pôr num registro do escopo: os grupos que valem nele (os de escolha única primeiro, que
 * são os "tipos") e depois as etiquetas soltas.
 */
export function sectionsFor(catalog: LabelCatalog, scope: string): LabelSection[] {
  const groups = catalog.groups
    .filter((group) => group.scopes.includes(scope))
    .sort((a, b) => (a.selection === b.selection ? byName(a, b) : a.selection === "One" ? -1 : 1));
  const sections: LabelSection[] = groups.map((group) => ({
    group,
    labels: catalog.labels.filter((label) => label.groupId === group.id),
  }));
  const loose = catalog.labels.filter((label) => label.groupId === null);
  if (loose.length > 0) {
    sections.push({ group: null, labels: loose });
  }
  return sections;
}

/**
 * Liga ou desliga uma etiqueta no conjunto do registro. Num grupo de escolha única, ligar uma desliga a
 * outra do mesmo grupo.
 */
export function toggleLabel(
  current: readonly string[],
  label: Pick<LabelItem, "id" | "groupId">,
  catalog: LabelCatalog,
): string[] {
  if (current.includes(label.id)) {
    return current.filter((id) => id !== label.id);
  }
  const group = catalog.groups.find((candidate) => candidate.id === label.groupId);
  if (group?.selection === "One") {
    const siblings = new Set(
      catalog.labels.filter((candidate) => candidate.groupId === group.id).map((candidate) => candidate.id),
    );
    return [...current.filter((id) => !siblings.has(id)), label.id];
  }
  return [...current, label.id];
}

/**
 * As etiquetas de um registro, do catálogo, na ordem de mostrar: as dos grupos de escolha única primeiro
 * (o "tipo"), depois as de outros grupos, depois as soltas; dentro de cada parte, por nome. As que
 * sumiram do catálogo ficam de fora.
 */
export function labelsOf(ids: readonly string[], catalog: LabelCatalog | undefined): LabelItem[] {
  if (!catalog) {
    return [];
  }
  const rank = (label: LabelItem) => {
    if (label.groupId === null) return 2;
    const group = catalog.groups.find((candidate) => candidate.id === label.groupId);
    return group?.selection === "One" ? 0 : 1;
  };
  return catalog.labels
    .filter((label) => ids.includes(label.id))
    .sort((a, b) => rank(a) - rank(b) || byName(a, b));
}

/** A frase da regra de um grupo, para a tela de configuração. */
export function describeGroup(group: LabelGroup, catalog: Pick<LabelCatalog, "scopes">): string {
  const where = catalog.scopes
    .filter((scope) => group.scopes.includes(scope.id))
    .map((scope) => scope.name)
    .join(" e ");
  const parts = [group.selection === "One" ? "Uma por registro" : "Várias por registro", where];
  if (group.required) {
    parts.push("obrigatória");
  }
  return parts.filter(Boolean).join(" · ");
}
