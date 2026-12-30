// O texto da ajuda do app (help/ na raiz do repositório, compilado no build pelo plugin da ajuda) para a
// casca: o índice num pedaço à parte, baixado só quando a ajuda, a busca ou um ⓘ precisa dele.
import { latestNews } from "virtual:help-latest-news";
import type { HelpContentConfig } from "@foundation/app-shell/help/content";

export const helpContent: HelpContentConfig = {
  loadIndex: () => import("virtual:help-index"),
  latestNews,
  setupPath: "/settings/setup",
};
