// Os módulos que o plugin da ajuda gera no build. No app: `/// <reference types="@foundation/help-content/client" />`.
declare module "virtual:help-index" {
  import type { HelpArticleContent, HelpEntry } from "@foundation/app-shell/help/model";

  export const entries: HelpEntry[];
  export const articles: Record<string, () => Promise<{ default: HelpArticleContent }>>;
}

declare module "virtual:help-latest-news" {
  /** O dia da novidade mais nova ("2026-10-23"), ou nulo sem nenhuma. */
  export const latestNews: string | null;
}
