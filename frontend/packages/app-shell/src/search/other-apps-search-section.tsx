// A seção da paleta com os registros dos outros apps: quem procura um código não precisa saber em que app
// ele está. Só pergunta aos apps que a pessoa pode abrir, e cada um responde com o acesso que ela tem lá.
import { useQueries, useQuery } from "@tanstack/react-query";
import { AppWindowIcon } from "lucide-react";
import { useEffect } from "react";
import { CommandGroup } from "@foundation/ui/components/command";
import { ecosystemAppsOptions } from "@foundation/app-shell/identity/queries";
import { leaveApp } from "@foundation/app-shell/lib/navigation";
import { setPaletteLateResults } from "@foundation/app-shell/palette/store";
import {
  MIN_RECORD_SEARCH_LENGTH,
  recordSearchOptions,
} from "@foundation/app-shell/search/record-search-api";
import { RecordItem } from "@foundation/app-shell/search/record-search-section";
import { useSettled } from "@foundation/app-shell/search/use-settled";

const APPS_GROUP = "apps";
const SECTION_ID = "other-apps-search";

/** Os primeiros de cada tipo: a lista é um atalho para o outro app, não a busca inteira dele. */
const PER_KIND = 3;

/**
 * Os registros achados nos outros apps, cada um com o nome do app no fim da linha. É uma chamada por app: o
 * lento chega depois sem segurar os outros, e o que está fora do ar só não aparece. Espera a pessoa parar um
 * pouco mais que a busca do próprio app, porque cada busca aqui pergunta a vários.
 */
export function OtherAppsSearchSection({ close, search }: { close: () => void; search: string }) {
  const typed = search.trim();
  const text = useSettled(typed, 400);
  const searching = typed.length >= MIN_RECORD_SEARCH_LENGTH;
  const apps = useQuery({ ...ecosystemAppsOptions, enabled: searching });
  const others = (apps.data?.apps ?? []).filter((app) => app.group === APPS_GROUP && !app.current);
  const results = useQueries({
    queries: others.map((app) => recordSearchOptions(text, { app: app.id, limit: PER_KIND })),
  });

  // Enquanto a pessoa digita, a resposta do texto anterior não fica na tela como se fosse a do novo.
  const rows =
    searching && text === typed
      ? others.flatMap((app, index) =>
          (results[index]?.data?.groups ?? []).flatMap((group) =>
            group.hits.map((hit) => ({ app, kind: group.kind, label: group.label, hit })),
          ),
        )
      : [];

  useEffect(() => {
    setPaletteLateResults(SECTION_ID, rows.length);
    return () => setPaletteLateResults(SECTION_ID, 0);
  }, [rows.length]);

  if (rows.length === 0) {
    return null;
  }

  return (
    <CommandGroup heading="Em outros apps" forceMount>
      {rows.map(({ app, kind, label, hit }) => (
        <RecordItem
          key={`${app.id}:${kind}:${hit.id}`}
          record={{
            kind: `${app.id}:${kind}`,
            id: hit.id,
            title: hit.title,
            subtitle: hit.subtitle ?? undefined,
          }}
          icon={AppWindowIcon}
          label={`${label} · ${app.name}`}
          forceMount
          onSelect={() => {
            close();
            leaveApp(hit.url);
          }}
        />
      ))}
    </CommandGroup>
  );
}
