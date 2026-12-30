// A mecânica de marcar alguém num texto com "@": achar o que está sendo digitado, sugerir quem
// combina e pôr o nome no lugar. Não sabe como a menção é guardada (isso é de quem usa): no campo,
// a menção é sempre "@Nome".

export type MentionPerson = { id: string; name: string };

/** A menção sendo digitada: do "@" (`start`) até o cursor (`end`), e o que vem depois do "@". */
export type MentionQuery = { start: number; end: number; query: string };

const MAX_QUERY_LENGTH = 40;

/** O que pode vir antes do "@" para ele abrir uma menção: nada, espaço ou abertura de pontuação. */
const OPENERS = /[\s([{"'“‘]/;

/**
 * A menção que está sendo digitada antes do cursor, ou nada. Um "@" no meio de uma palavra (um
 * e-mail) não abre menção, nem um "@" seguido de espaço; a busca acaba na quebra de linha.
 */
export function findMentionQuery(text: string, caret: number): MentionQuery | null {
  const before = text.slice(0, caret);
  const start = before.lastIndexOf("@");
  if (start < 0) return null;

  const previous = start === 0 ? "" : before.charAt(start - 1);
  if (previous && !OPENERS.test(previous)) return null;

  const query = before.slice(start + 1);
  if (query.length > MAX_QUERY_LENGTH || query.startsWith(" ") || /[\n@]/.test(query)) return null;

  return { start, end: caret, query };
}

const normalize = (text: string) =>
  text
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLowerCase()
    .replace(/\s+/g, " ")
    .trim();

/**
 * Quem combina com o que foi digitado, sem acento e sem diferença de maiúscula: o começo do nome ou
 * de qualquer palavra dele ("so" acha "Ana Souza"). Quem começa pelo termo vem primeiro.
 */
export function matchPeople<Person extends MentionPerson>(
  people: readonly Person[],
  query: string,
  limit = 8,
): Person[] {
  const term = normalize(query);
  if (!term) return people.slice(0, limit);

  const starts: Person[] = [];
  const contains: Person[] = [];
  for (const person of people) {
    const name = normalize(person.name);
    if (name.startsWith(term)) starts.push(person);
    else if (name.includes(` ${term}`)) contains.push(person);
  }

  return [...starts, ...contains].slice(0, limit);
}

/**
 * Troca o que foi digitado depois do "@" pelo nome escolhido, com um espaço para seguir escrevendo
 * (menos quando já vem espaço ou pontuação).
 */
export function insertMention(
  text: string,
  query: MentionQuery,
  person: MentionPerson,
): { text: string; caret: number } {
  const after = text.slice(query.end);
  const mention = `@${person.name}${/^[\s,.;:!?)\]}]/.test(after) ? "" : " "}`;
  return {
    text: text.slice(0, query.start) + mention + after,
    caret: query.start + mention.length,
  };
}

/** As iniciais para o avatar de quem é sugerido: "Ana Souza" vira "AS". */
export function initials(name: string): string {
  const words = name.trim().split(/\s+/).filter(Boolean);
  const letters = words.length > 1 ? [words[0]!, words[words.length - 1]!] : words.slice(0, 1);
  return letters.map((word) => word.charAt(0).toUpperCase()).join("");
}
