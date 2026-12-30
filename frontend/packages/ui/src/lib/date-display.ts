// Como os dias aparecem nos seletores: por extenso curto, em português.
import { parseIsoDate } from "@foundation/ui/lib/iso-date";

const dayFormatter = new Intl.DateTimeFormat("pt-BR", { dateStyle: "medium" });
const dayMonthFormatter = new Intl.DateTimeFormat("pt-BR", { day: "numeric", month: "short" });
const typedFormatter = new Intl.DateTimeFormat("pt-BR", {
  day: "2-digit",
  month: "2-digit",
  year: "numeric",
});

/** "2026-10-15" → "15 de out. de 2026"; vazio quando não é um dia. */
export function formatIsoDate(value: string | undefined | null): string {
  const date = parseIsoDate(value);
  return date ? dayFormatter.format(date) : "";
}

/** "2026-10-15" → "15/10/2026", como se digita no campo do calendário. */
export function formatTypedDate(value: string | undefined | null): string {
  const date = parseIsoDate(value);
  return date ? typedFormatter.format(date) : "";
}

/**
 * Um período por extenso, sem repetir o ano quando as duas pontas caem no mesmo:
 * "15 de out. – 22 de out. de 2026", "a partir de 15 de out. de 2026", "até 22 de out. de 2026".
 */
export function formatIsoRange(from: string | undefined | null, to: string | undefined | null): string {
  const start = parseIsoDate(from);
  const end = parseIsoDate(to);
  if (start && end) {
    if (from === to) return dayFormatter.format(start);
    const sameYear = start.getFullYear() === end.getFullYear();
    return `${sameYear ? dayMonthFormatter.format(start) : dayFormatter.format(start)} – ${dayFormatter.format(end)}`;
  }
  if (start) return `a partir de ${dayFormatter.format(start)}`;
  if (end) return `até ${dayFormatter.format(end)}`;
  return "";
}

/**
 * Até onde o cabeçalho deixa ir: os limites quando há, senão de cem anos atrás a quinze à frente
 * (datas de nascimento e contratos longos cabem; a lista de anos não fica infinita).
 */
export function calendarBounds(min: string | undefined, max: string | undefined, now = new Date()) {
  return {
    startMonth: parseIsoDate(min) ?? new Date(now.getFullYear() - 100, 0, 1),
    endMonth: parseIsoDate(max) ?? new Date(now.getFullYear() + 15, 11, 31),
  };
}
