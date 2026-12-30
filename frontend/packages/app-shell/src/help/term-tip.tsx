import { useQuery } from "@tanstack/react-query";
import { HelpTip } from "@foundation/ui/composed/help-tip";
import { helpIndexOptions, useHelpContent } from "@foundation/app-shell/help/content";
import { openHelp } from "@foundation/app-shell/help/store";

/**
 * O ⓘ de um termo do glossário (o arquivo `terms/<term>.md` da ajuda do app) ao lado de um rótulo: o resumo do termo num
 * balão e "Saiba mais", que abre o termo na ajuda. Use só onde o rótulo não se explica sozinho.
 */
export function TermTip({ term }: { term: string }) {
  const { loadIndex } = useHelpContent();
  const index = useQuery(helpIndexOptions(loadIndex));
  const entry = index.data?.entries.find((candidate) => candidate.id === `terms/${term}`);
  const title = entry?.title ?? "Este campo";

  return (
    <HelpTip
      label={`O que é ${title}?`}
      title={title}
      more={{ label: "Saiba mais", onSelect: () => openHelp(`terms/${term}`) }}
    >
      {entry?.summary ?? "Carregando a explicação…"}
    </HelpTip>
  );
}
