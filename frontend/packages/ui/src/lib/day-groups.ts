/** Um trecho de uma lista por data: o rótulo ("Hoje", "Ontem", "Esta semana", "setembro de 2026") e os itens. */
export type DayGroup<Item> = { key: string; label: string; items: Item[] };

const DAY = 24 * 60 * 60 * 1000;

const monthFormatter = new Intl.DateTimeFormat("pt-BR", { month: "long", year: "numeric" });

/**
 * Agrupa uma lista já ordenada do mais novo para o mais antigo em Hoje, Ontem, Esta semana (os últimos
 * sete dias), Este mês e depois um grupo por mês. A ordem dos itens é mantida; a das datas, também.
 */
export function groupByDay<Item>(
  items: readonly Item[],
  dateOf: (item: Item) => string | Date,
  now: Date = new Date(),
): DayGroup<Item>[] {
  const today = new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime();
  const groups: DayGroup<Item>[] = [];

  for (const item of items) {
    const at = new Date(dateOf(item));
    const { key, label } = bucket(at, today, now);
    const last = groups[groups.length - 1];
    if (last?.key === key) {
      last.items.push(item);
    } else {
      groups.push({ key, label, items: [item] });
    }
  }

  return groups;
}

function bucket(at: Date, today: number, now: Date): { key: string; label: string } {
  const time = at.getTime();
  if (time >= today) return { key: "today", label: "Hoje" };
  if (time >= today - DAY) return { key: "yesterday", label: "Ontem" };
  if (time >= today - 6 * DAY) return { key: "week", label: "Esta semana" };
  if (at.getFullYear() === now.getFullYear() && at.getMonth() === now.getMonth())
    return { key: "month", label: "Este mês" };
  const label = monthFormatter.format(at);
  return {
    key: `${at.getFullYear()}-${at.getMonth()}`,
    label: label.charAt(0).toUpperCase() + label.slice(1),
  };
}
