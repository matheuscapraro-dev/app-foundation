// Atalhos prontos dos seletores de data, para as escolhas mais comuns. Todos relativos a hoje.
import { isoDaysFromToday, toIsoDate } from "@foundation/ui/lib/iso-date";

/** Um atalho do seletor ("Em 1 semana"); `value` no formato "2026-10-15". */
export type DatePreset = { label: string; value: string };

/** Um atalho de período ("Últimos 30 dias"), com as duas pontas inclusive. */
export type DateRangePreset = { label: string; from: string; to: string };

/** O último dia do mês daqui a `months` meses (0 = este mês). */
export function isoEndOfMonth(months = 0, now: Date = new Date()): string {
  return toIsoDate(new Date(now.getFullYear(), now.getMonth() + months + 1, 0));
}

/** Para quando algo deve acontecer (previsão, retorno, prazo longo). */
export function futureDatePresets(now: Date = new Date()): DatePreset[] {
  return [
    { label: "Em 1 semana", value: isoDaysFromToday(7, now) },
    { label: "Fim do mês", value: isoEndOfMonth(0, now) },
    { label: "Em 30 dias", value: isoDaysFromToday(30, now) },
    { label: "Em 90 dias", value: isoDaysFromToday(90, now) },
  ];
}

/** Para prazos curtos: dias e semanas, não meses. */
export function shortDatePresets(now: Date = new Date()): DatePreset[] {
  return [
    { label: "Hoje", value: isoDaysFromToday(0, now) },
    { label: "Amanhã", value: isoDaysFromToday(1, now) },
    { label: "Em 3 dias", value: isoDaysFromToday(3, now) },
    { label: "Em 1 semana", value: isoDaysFromToday(7, now) },
    { label: "Em 2 semanas", value: isoDaysFromToday(14, now) },
  ];
}

/** Para o começo de algo que já passou (filtros de "a partir de"). */
export function pastDatePresets(now: Date = new Date()): DatePreset[] {
  return [
    { label: "Hoje", value: isoDaysFromToday(0, now) },
    { label: "Há 7 dias", value: isoDaysFromToday(-7, now) },
    { label: "Há 30 dias", value: isoDaysFromToday(-30, now) },
    { label: "Começo do mês", value: toIsoDate(new Date(now.getFullYear(), now.getMonth(), 1)) },
  ];
}

/** Períodos que terminam hoje, para filtros e relatórios. */
export function pastRangePresets(now: Date = new Date()): DateRangePreset[] {
  const today = isoDaysFromToday(0, now);
  const year = now.getFullYear();
  const month = now.getMonth();
  return [
    { label: "Hoje", from: today, to: today },
    { label: "Últimos 7 dias", from: isoDaysFromToday(-6, now), to: today },
    { label: "Últimos 30 dias", from: isoDaysFromToday(-29, now), to: today },
    { label: "Este mês", from: toIsoDate(new Date(year, month, 1)), to: today },
    {
      label: "Mês passado",
      from: toIsoDate(new Date(year, month - 1, 1)),
      to: toIsoDate(new Date(year, month, 0)),
    },
    { label: "Este ano", from: toIsoDate(new Date(year, 0, 1)), to: today },
  ];
}
