// Busca por texto nas listas locais (o SelectBox com busca). O filtro padrão do cmdk é aproximado (letras
// na ordem, com buracos) e também olha o `value`, que é um id: digitar "1020" achava quase tudo, porque
// os dígitos aparecem espalhados nos UUIDs. Aqui cada palavra digitada precisa aparecer em algum dos
// textos da opção, sem diferença de maiúsculas nem de acentos; o id nunca entra. O que não casa some
// e o que casa vem por relevância. A ordem é feita aqui (`rankByText`), não pelo cmdk: o cmdk 1.1
// ordena as opções dentro do grupo, mas não acha os grupos para reordenar (procura pelo id do grupo
// num atributo que guarda o título), e numa lista agrupada o melhor resultado ficava lá embaixo.

const normalize = (text: string) =>
  text
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLocaleLowerCase("pt-BR");

/** Pedaços de letras e dígitos: "SAE 1010/1020" vira ["sae", "1010", "1020"]. */
const tokensOf = (text: string) => text.split(/[^\p{L}\p{N}]+/u).filter(Boolean);

// Quanto vale cada jeito de casar uma palavra, do mais forte ao mais fraco.
const LABEL_STARTS = 1;
const LABEL_WORD = 0.8;
const OTHER_WORD = 0.6;
const LABEL_PREFIX = 0.5;
const OTHER_PREFIX = 0.35;
const CONTAINS = 0.2;

type Field = { text: string; tokens: string[] };

const fieldOf = (text: string): Field => {
  const normalized = normalize(text);
  return { text: normalized, tokens: tokensOf(normalized) };
};

function wordScore(word: string, label: Field, others: readonly Field[]): number {
  if (label.text.startsWith(word)) return LABEL_STARTS;
  if (label.tokens.includes(word)) return LABEL_WORD;
  if (others.some((field) => field.tokens.includes(word))) return OTHER_WORD;
  if (label.tokens.some((token) => token.startsWith(word))) return LABEL_PREFIX;
  if (others.some((field) => field.tokens.some((token) => token.startsWith(word)))) return OTHER_PREFIX;
  if (label.text.includes(word) || others.some((field) => field.text.includes(word))) return CONTAINS;
  return 0;
}

/**
 * A pontuação de uma opção para o que foi digitado, no formato do cmdk: 0 esconde, e quanto maior,
 * mais para cima. `texts[0]` é o nome da opção (o que aparece na lista); os outros (descrição,
 * palavras-chave) também acham a opção, com peso menor. Ordem de relevância de cada palavra: o nome
 * começa com ela > ela é uma palavra inteira do nome > palavra inteira dos outros textos > começo de
 * uma palavra > aparece no meio. Com várias palavras, todas precisam casar e vale a média.
 */
export function textSearchScore(search: string, texts: readonly string[]): number {
  const words = tokensOf(normalize(search));
  if (words.length === 0) return 1;
  const [label = "", ...rest] = texts;
  const labelField = fieldOf(label);
  const others = rest.map(fieldOf);
  let total = 0;
  for (const word of words) {
    const score = wordScore(word, labelField, others);
    if (score === 0) return 0;
    total += score;
  }
  return total / words.length;
}

/** Os itens que casam com `search`, do mais relevante para o menos (empate mantém a ordem original). */
export function rankByText<Item>(
  items: readonly Item[],
  search: string,
  textsOf: (item: Item) => readonly string[],
): { item: Item; score: number }[] {
  return items
    .map((item) => ({ item, score: textSearchScore(search, textsOf(item)) }))
    .filter(({ score }) => score > 0)
    .sort((a, b) => b.score - a.score);
}
