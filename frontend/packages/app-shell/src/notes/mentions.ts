// Como a menção mora no texto da nota: a API guarda `<@id>` (o id da conta), e a tela mostra
// "@Nome". Guardar o id faz a menção sobreviver a troca de nome e a dois colegas com o mesmo nome;
// a conversão de ida e volta fica aqui, com prova em mentions.test.ts.
import type { MentionPerson } from "@foundation/ui/lib/mentions";

/** O nome mostrado no lugar de quem foi marcado e não existe mais. */
export const REMOVED_PERSON = "pessoa removida";

const TOKEN = /<@([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})>/gi;

export type NoteSegment =
  | { kind: "text"; text: string }
  /** `name` nulo: a pessoa marcada não existe mais. */
  | { kind: "mention"; id: string; name: string | null };

/** O texto da nota em pedaços, para desenhar cada menção como um selo com o nome de hoje. */
export function noteSegments(body: string, mentions: readonly MentionPerson[]): NoteSegment[] {
  const names = new Map(mentions.map((person) => [person.id.toLowerCase(), person.name]));
  const segments: NoteSegment[] = [];
  let last = 0;

  for (const match of body.matchAll(TOKEN)) {
    if (match.index > last) segments.push({ kind: "text", text: body.slice(last, match.index) });
    const id = match[1]!.toLowerCase();
    segments.push({ kind: "mention", id, name: names.get(id) ?? null });
    last = match.index + match[0].length;
  }

  if (last < body.length) segments.push({ kind: "text", text: body.slice(last) });
  return segments;
}

/** O texto como uma pessoa lê e edita: cada menção vira "@Nome". */
export function toDraftText(body: string, mentions: readonly MentionPerson[]): string {
  return noteSegments(body, mentions)
    .map((segment) => (segment.kind === "text" ? segment.text : `@${segment.name ?? REMOVED_PERSON}`))
    .join("");
}

const escapeRegExp = (text: string) => text.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

/**
 * O texto digitado no formato da API: cada "@Nome" de quem foi escolhido vira `<@id>`. Os nomes mais
 * longos vão primeiro ("@Ana Paula" antes de "@Ana"), e o nome precisa terminar ali (não vale
 * "@Ana" dentro de "@Anabela"). Um "@Nome" de quem não foi escolhido na lista fica como texto.
 */
export function toNoteBody(text: string, people: readonly MentionPerson[]): string {
  const byId = new Map(people.map((person) => [person.id, person]));
  const longestFirst = [...byId.values()].sort((a, b) => b.name.length - a.name.length);

  return longestFirst.reduce(
    (body, person) =>
      body.replace(new RegExp(`@${escapeRegExp(person.name)}(?![\\p{L}\\p{N}])`, "gu"), `<@${person.id}>`),
    text,
  );
}
