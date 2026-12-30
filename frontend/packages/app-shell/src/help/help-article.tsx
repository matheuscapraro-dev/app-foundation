import { useQuery } from "@tanstack/react-query";
import { useEffect, useRef } from "react";
import { PlayIcon } from "lucide-react";
import { Button } from "@foundation/ui/components/button";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { ErrorState } from "@foundation/ui/composed/error-state";
import {
  KIND_LABELS,
  type HelpArticleContent,
  type HelpEntry,
  type TourStep,
} from "@foundation/app-shell/help/model";

// O corpo vem pronto do build (Markdown do próprio app, nunca texto de quem usa). Os estilos ficam
// aqui para o artigo ter a mesma cara em todo app.
const BODY =
  "flex flex-col gap-3 text-sm leading-relaxed text-foreground [&_a]:font-medium [&_a]:text-primary [&_a]:underline-offset-4 [&_a:hover]:underline [&_h2]:mt-2 [&_h2]:font-heading [&_h2]:text-sm [&_h2]:font-semibold [&_li]:mt-1 [&_ol]:list-decimal [&_ol]:pl-5 [&_strong]:font-semibold [&_ul]:list-disc [&_ul]:pl-5";

type HelpArticleProps = {
  entry: HelpEntry;
  loadArticle: (id: string) => Promise<HelpArticleContent>;
  /** Um link para outro artigo ou termo da ajuda (`data-help-link`). */
  onOpenArticle: (id: string) => void;
  /** Um link para uma tela do app (`data-app-link`), já com a busca: "/deals?new=true". */
  onNavigate: (href: string) => void;
  onStartTour?: (steps: TourStep[]) => void;
};

/** Um artigo da ajuda aberto: o tipo, o título, o resumo, o corpo e o "Mostrar como". */
export function HelpArticle({
  entry,
  loadArticle,
  onOpenArticle,
  onNavigate,
  onStartTour,
}: HelpArticleProps) {
  const article = useQuery({
    queryKey: ["help-article", entry.id],
    queryFn: () => loadArticle(entry.id),
    staleTime: Infinity,
  });
  const body = useRef<HTMLDivElement>(null);

  // Os links do corpo são do HTML do build: a navegação é interceptada aqui, sem recarregar a página.
  useEffect(() => {
    const element = body.current;
    if (!element) {
      return;
    }
    const onClick = (event: MouseEvent) => {
      const link = (event.target as Element | null)?.closest("a");
      if (!link || event.metaKey || event.ctrlKey || event.shiftKey || event.button !== 0) {
        return;
      }
      const helpId = link.getAttribute("data-help-link");
      if (helpId) {
        event.preventDefault();
        onOpenArticle(helpId);
      } else if (link.hasAttribute("data-app-link")) {
        event.preventDefault();
        onNavigate(link.getAttribute("href") ?? "/");
      }
    };
    element.addEventListener("click", onClick);
    return () => element.removeEventListener("click", onClick);
  }, [article.data, onOpenArticle, onNavigate]);

  const tour = article.data?.tour;

  return (
    <article className="flex flex-col gap-4" aria-busy={article.isPending}>
      <header className="flex flex-col gap-1">
        <span className="text-xs font-medium text-muted-foreground">{KIND_LABELS[entry.kind]}</span>
        <h2 className="font-heading text-lg leading-tight font-semibold">{entry.title}</h2>
        <p className="text-sm text-muted-foreground">{entry.summary}</p>
      </header>
      {tour && tour.length > 0 && onStartTour ? (
        <Button variant="outline" size="sm" className="self-start" onClick={() => onStartTour(tour)}>
          <PlayIcon data-icon="inline-start" />
          Mostrar como
        </Button>
      ) : null}
      {article.isPending ? (
        <div className="flex flex-col gap-2" aria-label="Carregando o artigo">
          <Skeleton className="h-4 w-full" />
          <Skeleton className="h-4 w-11/12" />
          <Skeleton className="h-4 w-3/4" />
        </div>
      ) : article.isError ? (
        <ErrorState
          title="Não deu para abrir este artigo"
          description="Confira a conexão e tente de novo."
          onRetry={() => void article.refetch()}
        />
      ) : (
        <div ref={body} className={BODY} dangerouslySetInnerHTML={{ __html: article.data.html }} />
      )}
    </article>
  );
}
