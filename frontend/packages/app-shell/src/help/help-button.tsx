import { useQuery } from "@tanstack/react-query";
import { CircleHelpIcon } from "lucide-react";
import { useEffect } from "react";
import { Button } from "@foundation/ui/components/button";
import { Hint } from "@foundation/ui/composed/hint";
import { lazyOverlay } from "@foundation/app-shell/components/lazy-overlay";
import { helpStateOptions } from "@foundation/app-shell/help/api";
import { useHelpContent } from "@foundation/app-shell/help/content";
import { helpState, isTyping, toggleHelp } from "@foundation/app-shell/help/store";
import { useStoreValue } from "@foundation/app-shell/lib/store";

// O painel, o índice e o condutor do passeio só são baixados quando a ajuda abre (ou o ponteiro
// chega no botão): a casca leva só o botão e o atalho.
const HelpOverlay = lazyOverlay(() =>
  import("@foundation/app-shell/help/help-overlay").then((module) => module.HelpOverlay),
);

/**
 * O botão de ajuda do cabeçalho e os atalhos (`?` fora de um campo, e F1). A ajuda só aparece quando
 * a pessoa pede: nada abre sozinho.
 */
export function HelpButton() {
  const { latestNews } = useHelpContent();
  const open = useStoreValue(helpState, (state) => state.open);
  const touring = useStoreValue(helpState, (state) => state.tour !== null);
  const seen = useQuery(helpStateOptions);
  // Um ponto discreto quando há novidade que a pessoa não viu (nunca um balão nem um número).
  const unseen = Boolean(
    latestNews && seen.data && (!seen.data.lastSeenNews || latestNews > seen.data.lastSeenNews),
  );

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      const question =
        event.key === "?" && !event.ctrlKey && !event.metaKey && !event.altKey && !isTyping(event.target);
      if (event.key === "F1" || question) {
        event.preventDefault();
        toggleHelp();
      }
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, []);

  return (
    <>
      <Hint label="Ajuda (?)" side="bottom">
        <Button
          variant="ghost"
          size="icon-sm"
          className="relative"
          aria-label={unseen ? "Abrir a ajuda (há novidade)" : "Abrir a ajuda"}
          aria-haspopup="dialog"
          aria-expanded={open}
          onClick={toggleHelp}
          onPointerEnter={HelpOverlay.preload}
          onFocus={HelpOverlay.preload}
        >
          <CircleHelpIcon />
          {unseen ? (
            <span
              aria-hidden="true"
              className="absolute top-1 right-1 size-2 rounded-full bg-primary ring-2 ring-background"
            />
          ) : null}
        </Button>
      </Hint>
      <HelpOverlay open={open || touring} />
    </>
  );
}
