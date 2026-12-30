import { useMatches, useRouter } from "@tanstack/react-router";
import { availableSteps } from "@foundation/app-shell/help/anchors";
import { HelpPanel } from "@foundation/app-shell/help/help-panel";
import type { TourStep } from "@foundation/app-shell/help/model";
import { Tour } from "@foundation/app-shell/help/tour";
import { notifyInfo } from "@foundation/app-shell/lib/notify";
import { useQuery } from "@tanstack/react-query";
import { helpStateOptions, useUpdateHelpState } from "@foundation/app-shell/help/api";
import { useHelpIndex } from "@foundation/app-shell/help/content";
import { endTour, helpState, setHelpArticle, setHelpOpen, startTour } from "@foundation/app-shell/help/store";
import { useStoreValue } from "@foundation/app-shell/lib/store";

/** O painel de ajuda e o passeio em andamento. Baixado na primeira vez que a ajuda abre. */
export function HelpOverlay({ open }: { open: boolean }) {
  const articleId = useStoreValue(helpState, (state) => state.articleId);
  const tour = useStoreValue(helpState, (state) => state.tour);
  const matches = useMatches();
  const router = useRouter();
  const index = useHelpIndex();
  const seen = useQuery(helpStateOptions);
  const update = useUpdateHelpState();
  const routeId = matches.at(-1)?.fullPath || "/";

  const showMe = (steps: TourStep[]) => {
    if (availableSteps(steps).length === 0) {
      // O passeio aponta para uma tela que não é esta (ou para o que esta pessoa não vê).
      notifyInfo(
        "O que esse passeio mostra não está nesta tela. Abra a tela do artigo e toque em Mostrar como de novo.",
      );
      return;
    }
    startTour(steps);
  };

  return (
    <>
      <HelpPanel
        open={open && tour === null}
        onOpenChange={setHelpOpen}
        entries={index.entries}
        routeId={routeId}
        articleId={articleId}
        onArticleChange={setHelpArticle}
        loadArticle={index.loadArticle}
        onNavigate={(href) => void router.navigate({ href })}
        onStartTour={showMe}
        lastSeenNews={seen.data?.lastSeenNews}
        onNewsSeen={(date) => {
          if (!seen.data?.lastSeenNews || date > seen.data.lastSeenNews) {
            update.mutate({ lastSeenNews: date });
          }
        }}
      />
      {tour ? <Tour steps={tour} onEnd={endTour} /> : null}
    </>
  );
}
