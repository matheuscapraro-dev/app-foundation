/** Formatação para exibição, sempre em português do Brasil. */
const LOCALE = "pt-BR";

const dateFormatter = new Intl.DateTimeFormat(LOCALE, { dateStyle: "medium" });
const dateTimeFormatter = new Intl.DateTimeFormat(LOCALE, {
  dateStyle: "medium",
  timeStyle: "short",
});
const dayMonthFormatter = new Intl.DateTimeFormat(LOCALE, { day: "numeric", month: "short" });
const numberFormatter = new Intl.NumberFormat(LOCALE);
/** As opções de "valor em reais", para quem formata por conta própria (o número animado). */
export const CURRENCY_FORMAT = {
  style: "currency",
  currency: "BRL",
} as const satisfies Intl.NumberFormatOptions;
const currencyFormatter = new Intl.NumberFormat(LOCALE, CURRENCY_FORMAT);
const compactCurrencyFormatter = new Intl.NumberFormat(LOCALE, {
  style: "currency",
  currency: "BRL",
  notation: "compact",
  maximumFractionDigits: 1,
});

export function formatDate(value: string | Date): string {
  return dateFormatter.format(new Date(value));
}

/** Data para pouco espaço: "4 de out."; o ano só aparece quando não é o atual. */
export function formatShortDate(value: string | Date, now: Date = new Date()): string {
  const date = new Date(value);
  return date.getFullYear() === now.getFullYear() ? dayMonthFormatter.format(date) : formatDate(date);
}

export function formatDateTime(value: string | Date): string {
  return dateTimeFormatter.format(new Date(value));
}

export function formatNumber(value: number): string {
  return numberFormatter.format(value);
}

/** Valor em reais: "R$ 1.500,00". */
export function formatCurrency(value: number): string {
  return currencyFormatter.format(value);
}

/** Valor em reais abreviado, para totais em pouco espaço: "R$ 12,5 mil", "R$ 1,2 mi". */
export function formatCompactCurrency(value: number): string {
  return compactCurrencyFormatter.format(value);
}

const DAY_MS = 86_400_000;

/** Dias inteiros desde uma data (0 = menos de 24 horas). */
export function daysSince(value: string | Date, now: Date = new Date()): number {
  return Math.max(0, Math.floor((now.getTime() - new Date(value).getTime()) / DAY_MS));
}

/** "hoje", "há 1 dia", "há 12 dias": há quanto tempo algo aconteceu, em dias. */
export function formatDaysAgo(value: string | Date, now: Date = new Date()): string {
  const days = daysSince(value, now);
  return days === 0 ? "hoje" : days === 1 ? "há 1 dia" : `há ${days} dias`;
}

/**
 * Deixa legível um telefone gravado só com dígitos. Reconhece o formato brasileiro
 * (+55 DDD número, com ou sem o código do país); qualquer outro é devolvido como está.
 */
export function formatPhone(value: string | null | undefined): string {
  if (!value) {
    return "";
  }

  const digits = value.replace(/\D/g, "");
  const national = digits.length > 11 && digits.startsWith("55") ? digits.slice(2) : digits;
  const hasCountryCode = national !== digits;

  if (national.length !== 10 && national.length !== 11) {
    return value;
  }

  const areaCode = national.slice(0, 2);
  const prefix = national.slice(2, national.length - 4);
  const suffix = national.slice(-4);
  const formatted = `(${areaCode}) ${prefix}-${suffix}`;

  return hasCountryCode ? `+55 ${formatted}` : formatted;
}

/**
 * Até duas iniciais para avatares: "Ana Maria Souza" → "AS". Só letras contam: um contato que ainda
 * é só um telefone ("+55 11 98765-4321") vira "#".
 */
export function initials(name: string): string {
  const words = name
    .trim()
    .split(/\s+/)
    .map((word) => word.replace(/[^\p{L}]/gu, ""))
    .filter(Boolean);
  if (words.length === 0) {
    return "#";
  }
  const first = words[0]?.[0] ?? "";
  const last = words.length > 1 ? (words[words.length - 1]?.[0] ?? "") : "";
  return (first + last).toUpperCase();
}

export function firstName(name: string): string {
  return name.trim().split(/\s+/)[0] ?? name;
}

/**
 * O link que abre uma conversa no WhatsApp com o número. Número brasileiro gravado sem o código do
 * país (10 ou 11 dígitos) ganha o 55, que o WhatsApp exige.
 */
export function whatsAppUrl(phone: string): string {
  const digits = phone.replace(/\D/g, "");
  const international = digits.length === 10 || digits.length === 11 ? `55${digits}` : digits;
  return `https://wa.me/${international}`;
}
