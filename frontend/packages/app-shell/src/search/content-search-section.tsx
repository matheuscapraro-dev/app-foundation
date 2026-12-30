// A seção da paleta que busca no conteúdo escrito do app (notas, mensagens, comentários) enquanto a pessoa
// digita, e abre o trecho escolhido.
import { useQuery } from "@tanstack/react-query";
import { useRouter } from "@tanstack/react-router";
import { FileTextIcon, LoaderCircleIcon, type LucideIcon } from "lucide-react";
import { useEffect } from "react";
import { CommandGroup, CommandItem, CommandShortcut } from "@foundation/ui/components/command";
import { setPaletteLateResults } from "@foundation/app-shell/palette/store";
import { contentSearchOptions, MIN_SEARCH_LENGTH } from "@foundation/app-shell/search/api";
import { useSettled } from "@foundation/app-shell/search/use-settled";

/** Como cada tipo de conteúdo aparece: o nome curto e o ícone. Tipo sem entrada aparece com o ícone de texto. */
export type ContentKinds = Record<string, { label: string; icon?: LucideIcon }>;

export type ContentSearchConfig = {
  /** O título do grupo na paleta. Padrão: "No conteúdo". */
  heading?: string;
  kinds?: ContentKinds;
  /** Só nestes tipos; vazio: em todos os que a pessoa vê. */
  only?: readonly string[];
};

/**
 * Os trechos achados para o que foi digitado (a partir de três letras). O servidor já ordenou e filtrou
 * pelo que a pessoa pode ver, e acha também pelo sentido: os itens não passam pelo filtro de letras da
 * paleta (`forceMount`), e contam para o "Nada encontrado" por `setPaletteLateResults`. Sem permissão para buscar (403) ou com erro, a seção some: a paleta continua servindo.
 */
export function ContentSearchSection({
  close,
  search,
  heading = "No conteúdo",
  kinds = {},
  only = [],
}: { close: () => void; search: string } & ContentSearchConfig) {
  const router = useRouter();
  const text = useSettled(search.trim());
  const typed = search.trim().length >= MIN_SEARCH_LENGTH;
  const results = useQuery(contentSearchOptions(text, { kinds: only }));
  const hits = (results.data?.items ?? []).filter((hit) => hit.path);
  const waiting = typed && (results.isFetching || text !== search.trim());
  const hidden = !typed || results.isError || (!waiting && hits.length === 0);
  const shown = hidden ? 0 : Math.max(hits.length, 1);

  useEffect(() => {
    setPaletteLateResults("content-search", shown);
    return () => setPaletteLateResults("content-search", 0);
  }, [shown]);

  if (hidden) {
    return null;
  }

  return (
    <CommandGroup heading={heading} forceMount>
      {waiting && hits.length === 0 ? (
        <CommandItem forceMount disabled value="buscando">
          <LoaderCircleIcon className="animate-spin motion-reduce:animate-none" />
          <span className="text-muted-foreground">Buscando…</span>
        </CommandItem>
      ) : null}
      {hits.map((hit) => {
        const kind = kinds[hit.kind];
        const Icon = kind?.icon ?? FileTextIcon;
        return (
          <CommandItem
            key={`${hit.kind}:${hit.sourceId}`}
            forceMount
            value={`${hit.kind}:${hit.sourceId}`}
            onSelect={() => {
              close();
              void router.navigate({ href: hit.path! });
            }}
          >
            <Icon />
            <span className="flex min-w-0 flex-col">
              <span className="truncate">{hit.title}</span>
              <span className="truncate text-xs text-muted-foreground">{hit.snippet}</span>
            </span>
            {kind ? (
              <CommandShortcut className="shrink-0 tracking-normal">{kind.label}</CommandShortcut>
            ) : null}
          </CommandItem>
        );
      })}
    </CommandGroup>
  );
}
