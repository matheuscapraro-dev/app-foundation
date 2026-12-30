// Dias no formato que a API troca ("2026-10-15"), sempre no fuso de quem usa.

/** "2026-10-15" vira a data local (meia-noite daqui), sem o deslocamento de fuso de `new Date(texto)`. */
export function parseIsoDate(value: string | undefined | null): Date | undefined {
  const match = value ? /^(\d{4})-(\d{2})-(\d{2})$/.exec(value) : null;
  if (!match) return undefined;
  return new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3]));
}

/** A data local no formato que a API troca: "2026-10-15". */
export function toIsoDate(date: Date): string {
  const pad = (value: number) => String(value).padStart(2, "0");
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

const isoPattern = /^(\d{4})-(\d{2})-(\d{2})$/;
const typedPattern = /^(\d{1,2})[/.-](\d{1,2})(?:[/.-](\d{2}|\d{4}))?$/;

/** O dia `days` dias depois de hoje (negativo: antes), no formato "2026-10-15". */
export function isoDaysFromToday(days: number, now: Date = new Date()): string {
  return toIsoDate(new Date(now.getFullYear(), now.getMonth(), now.getDate() + days));
}

/**
 * O que a pessoa digitou no campo do calendário, como dia da API: "15/10/2026", "15/10/26",
 * "15/10" (ano corrente), "15.10.2026", "2026-10-15", "hoje", "amanhã" e "ontem". Dia que não existe
 * (31/02) ou texto que não é data dá `undefined`.
 */
export function parseTypedDate(text: string, now: Date = new Date()): string | undefined {
  const value = text.trim().toLowerCase();
  if (!value) return undefined;
  const words: Record<string, number> = { hoje: 0, amanha: 1, amanhã: 1, ontem: -1 };
  if (value in words) return isoDaysFromToday(words[value]!, now);
  if (isoPattern.test(value)) return validIso(value);

  const match = typedPattern.exec(value);
  if (!match) return undefined;
  const day = Number(match[1]);
  const month = Number(match[2]);
  const year =
    match[3] === undefined ? now.getFullYear() : Number(match[3].length === 2 ? `20${match[3]}` : match[3]);
  const date = new Date(year, month - 1, day);
  return date.getFullYear() === year && date.getMonth() === month - 1 && date.getDate() === day
    ? toIsoDate(date)
    : undefined;
}

// "2026-02-31" casa com o formato mas não existe: o Date rola para março.
function validIso(value: string): string | undefined {
  const date = parseIsoDate(value);
  return date && toIsoDate(date) === value ? value : undefined;
}
