// A busca da lista longa do SelectBox: filtra e ordena as opções (e os grupos) por relevância.
import { rankByText } from "@foundation/ui/lib/text-search";
import type { OptionGroup, SelectBoxOption } from "@foundation/ui/composed/select-box-parts";

/** Os textos em que a busca procura: o nome primeiro (pesa mais), depois descrição e palavras-chave. */
export const searchTextsOf = (option: SelectBoxOption) => [
  option.label,
  ...(option.description ? [option.description] : []),
  ...(option.keywords ?? []),
];

/**
 * Os grupos filtrados pela busca: em cada grupo só as opções que casam, da mais relevante para a
 * menos; os grupos vazios somem e os outros sobem pela melhor opção. Sem busca, tudo como veio.
 */
export function searchGroups<Value extends string>(
  groups: readonly OptionGroup<Value>[],
  search: string,
): OptionGroup<Value>[] {
  if (search.trim() === "") return [...groups];
  return groups
    .map(({ title, items }) => ({ title, ranked: rankByText(items, search, searchTextsOf) }))
    .filter(({ ranked }) => ranked.length > 0)
    .sort((a, b) => (b.ranked[0]?.score ?? 0) - (a.ranked[0]?.score ?? 0))
    .map(({ title, ranked }) => ({ title, items: ranked.map(({ item }) => item) }));
}
