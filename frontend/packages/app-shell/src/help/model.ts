// A ajuda dentro do app: o índice dos artigos (gerado no build a partir dos arquivos Markdown do app)
// e as regras puras sobre ele (o que vale para esta tela, o que a pessoa pode ver, a busca). O texto
// de cada artigo é baixado só quando ele abre (`HelpArticleContent`).

/** As pastas da ajuda: telas, como fazer, glossário e novidades. */
export type HelpKind = "screens" | "tasks" | "terms" | "news";

/** Como cada pasta se chama na tela. */
export const KIND_LABELS = {
  screens: "Nesta tela",
  tasks: "Como fazer",
  terms: "Glossário",
  news: "Novidades",
} as const satisfies Record<HelpEntry["kind"], string>;

/** Uma entrada do índice: o que basta para listar, buscar e escolher um artigo. */
export type HelpEntry = {
  /** O caminho do arquivo sem `.md`: "tasks/merge-contacts". */
  id: string;
  kind: HelpKind;
  title: string;
  summary: string;
  /** As rotas em que o artigo é sugerido, como no roteador ("/deals/$dealId"). */
  routes: string[];
  /** Quem não tem a permissão não vê o artigo. */
  permission?: string;
  keywords: string[];
  /** Só nas novidades: o dia da entrega ("2026-10-22"). */
  date?: string;
  /** Se o artigo tem um passeio "Mostrar como". */
  hasTour?: boolean;
};

/** Um passo do passeio: o elemento marcado com `data-help="<anchor>"`, o título e o texto. */
export type TourStep = { anchor: string; title: string; body: string };

/** O que se baixa ao abrir um artigo: o corpo já em HTML (feito no build) e o passeio, se houver. */
export type HelpArticleContent = { html: string; tour?: TourStep[] };

/** "Pendência" → "pendencia": sem acento e em minúsculas, para buscar do jeito que se digita. */
export function normalizeText(text: string): string {
  return text.normalize("NFD").replace(/\p{M}/gu, "").toLowerCase();
}

const words = (text: string) =>
  normalizeText(text)
    .split(/[^\p{L}\p{N}]+/u)
    .filter(Boolean);

/** As entradas que esta pessoa pode ver. */
export function visibleEntries(entries: readonly HelpEntry[], permissions: readonly string[]): HelpEntry[] {
  return entries.filter((entry) => !entry.permission || permissions.includes(entry.permission));
}

/** O artigo da tela atual (pelo id da rota, "/deals/$dealId") e as tarefas que valem nela. */
export function entriesForRoute(entries: readonly HelpEntry[], routeId: string) {
  const here = entries.filter((entry) => entry.routes.includes(routeId));
  return {
    screen: here.find((entry) => entry.kind === "screens"),
    tasks: here.filter((entry) => entry.kind === "tasks"),
  };
}

/** Os termos do glossário em ordem alfabética, e as novidades da mais nova para a mais antiga. */
export function glossary(entries: readonly HelpEntry[]): HelpEntry[] {
  return entries
    .filter((entry) => entry.kind === "terms")
    .sort((left, right) => left.title.localeCompare(right.title, "pt-BR"));
}

export function news(entries: readonly HelpEntry[]): HelpEntry[] {
  return entries
    .filter((entry) => entry.kind === "news")
    .sort((left, right) => (right.date ?? "").localeCompare(left.date ?? ""));
}

/** Se há novidade depois da última que a pessoa viu (sem nenhuma vista, qualquer uma conta). */
export function hasUnseenNews(entries: readonly HelpEntry[], lastSeen: string | null | undefined): boolean {
  const latest = news(entries)[0]?.date;
  return Boolean(latest && (!lastSeen || latest > lastSeen));
}

/**
 * Busca por palavra, sem acento: cada palavra digitada precisa aparecer (no começo de uma palavra)
 * no título, nas palavras-chave ou no resumo. O título pesa mais que as palavras-chave, e elas mais
 * que o resumo; as novidades vêm por último. O índice tem algumas centenas de entradas: não precisa
 * de biblioteca.
 */
export function searchHelp(entries: readonly HelpEntry[], query: string, limit = 20): HelpEntry[] {
  const terms = words(query);
  if (terms.length === 0) {
    return [];
  }

  const scored: { entry: HelpEntry; score: number }[] = [];
  for (const entry of entries) {
    const title = words(entry.title);
    const keywords = entry.keywords.flatMap(words);
    const summary = words(entry.summary);
    let score = 0;
    for (const term of terms) {
      const hits = (list: string[]) => list.some((word) => word.startsWith(term));
      const termScore = hits(title) ? 6 : hits(keywords) ? 3 : hits(summary) ? 1 : 0;
      if (termScore === 0) {
        score = 0;
        break;
      }
      score += termScore;
    }
    if (score > 0) {
      scored.push({ entry, score: entry.kind === "news" ? score - 2 : score });
    }
  }

  return scored
    .sort(
      (left, right) => right.score - left.score || left.entry.title.localeCompare(right.entry.title, "pt-BR"),
    )
    .slice(0, limit)
    .map(({ entry }) => entry);
}
