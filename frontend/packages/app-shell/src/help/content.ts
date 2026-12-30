// De onde vem o texto da ajuda: o app compila os arquivos Markdown dele no build (o plugin de
// `@foundation/help-content`) e entrega aqui quem baixa o índice e o dia da última novidade.
import { queryOptions, useQuery } from "@tanstack/react-query";
import { createContext, use } from "react";
import { useMe } from "@foundation/app-shell/identity/session";
import { visibleEntries, type HelpArticleContent, type HelpEntry } from "@foundation/app-shell/help/model";

export type HelpIndex = {
  entries: HelpEntry[];
  articles: Record<string, () => Promise<{ default: HelpArticleContent }>>;
};

export type HelpContentConfig = {
  /** Baixa o índice: `() => import("virtual:help-index")`. Um pedaço à parte, só quando a ajuda precisa. */
  loadIndex: () => Promise<HelpIndex>;
  /** O dia da novidade mais nova (`latestNews` de `virtual:help-latest-news`), ou nulo. */
  latestNews: string | null;
  /** A tela de primeiros passos do app (`/settings/setup`), para o "Ver todos os passos". */
  setupPath: string;
};

export const HelpContentContext = createContext<HelpContentConfig | null>(null);

export function useHelpContent(): HelpContentConfig {
  const config = use(HelpContentContext);
  if (!config) {
    throw new Error("A ajuda precisa do HelpContentContext com o conteúdo do app.");
  }
  return config;
}

/** O índice da ajuda (um só por app: não muda até a próxima versão do front). */
export const helpIndexOptions = (load: HelpContentConfig["loadIndex"]) =>
  queryOptions({
    queryKey: ["help", "index"],
    queryFn: async () => {
      const module = await load();
      return { entries: module.entries, articles: module.articles };
    },
    staleTime: Infinity,
    gcTime: Infinity,
  });

/** O índice com só o que esta pessoa pode ver, e quem baixa cada artigo. `enabled`: baixar agora. */
export function useHelpIndex(enabled = true) {
  const me = useMe();
  const { loadIndex } = useHelpContent();
  const index = useQuery({ ...helpIndexOptions(loadIndex), enabled });
  return {
    entries: index.data ? visibleEntries(index.data.entries, me.permissions) : [],
    loadArticle: async (id: string): Promise<HelpArticleContent> => {
      const load = index.data?.articles[id];
      return load ? (await load()).default : { html: "" };
    },
    isPending: index.isPending,
  };
}
