import type { ReactNode } from "react";
import { Button } from "@foundation/ui/components/button";
import { openHelp, type HelpArticleId } from "@foundation/app-shell/help/store";

/**
 * "Saiba mais": abre a ajuda num artigo (o de uma lista vazia, o de uma configuração). O id sai de
 * `helpArticle(...)`, para a prova da ajuda conferir que ele existe.
 */
export function HelpLink({
  article,
  children = "Saiba mais",
}: {
  article: HelpArticleId;
  children?: ReactNode;
}) {
  return (
    <Button variant="link" size="sm" className="h-auto px-0" onClick={() => openHelp(article)}>
      {children}
    </Button>
  );
}
