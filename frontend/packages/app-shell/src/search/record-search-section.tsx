// A seção da paleta que acha os registros do app (o pedido, o orçamento, o fornecedor) pelo código ou
// pelo nome, enquanto a pessoa digita. Quem descreve cada tipo é o servidor (`IRecordSource` da plataforma):
// a mesma fonte serve aqui e na paleta dos outros apps. O app só diz o ícone de cada tipo.
import { useQuery } from "@tanstack/react-query";
import { useRouter } from "@tanstack/react-router";
import { FileSearchIcon, HistoryIcon, LoaderCircleIcon, type LucideIcon } from "lucide-react";
import { useEffect } from "react";
import { CommandGroup, CommandItem, CommandShortcut } from "@foundation/ui/components/command";
import { useMe } from "@foundation/app-shell/identity/session";
import { setPaletteLateResults } from "@foundation/app-shell/palette/store";
import {
  MIN_RECORD_SEARCH_LENGTH,
  recordSearchOptions,
} from "@foundation/app-shell/search/record-search-api";
import {
  rememberRecentRecord,
  useRecentRecords,
  type RecentRecord,
} from "@foundation/app-shell/search/recent-records";
import { useSettled } from "@foundation/app-shell/search/use-settled";

export type RecordSearchConfig = {
  /** O app (`sample`): separa os abertos há pouco de um app dos de outro no mesmo navegador. */
  app: string;
  /** O ícone de cada tipo que o servidor acha (`order`, `supplier`); tipo sem ícone usa um padrão. */
  icons: Readonly<Record<string, LucideIcon>>;
  /** O título do grupo. Padrão: "Registros". */
  heading?: string;
};

const SECTION_ID = "record-search";

/**
 * Com algo digitado, os registros achados. Com o campo vazio, os que a pessoa abriu há pouco por aqui. Os
 * itens vêm do servidor, então não passam pelo filtro de letras da paleta (`forceMount`) e contam para o
 * "Nada encontrado" por `setPaletteLateResults`.
 */
export function RecordSearchSection({
  close,
  search,
  app,
  icons,
  heading = "Registros",
}: { close: () => void; search: string } & RecordSearchConfig) {
  const me = useMe();
  const router = useRouter();
  const scope = `${app}:${me.tenant.id}`;
  const recent = useRecentRecords(scope);
  const typed = search.trim();
  const text = useSettled(typed);
  const searching = typed.length >= MIN_RECORD_SEARCH_LENGTH;
  const results = useQuery(recordSearchOptions(text));
  const groups = results.data?.groups ?? [];
  const found = groups.reduce((total, group) => total + group.hits.length, 0);
  const waiting = searching && (text !== typed || results.isFetching);
  const shown = !searching ? 0 : found > 0 ? found : waiting ? 1 : 0;

  useEffect(() => {
    setPaletteLateResults(SECTION_ID, shown);
    return () => setPaletteLateResults(SECTION_ID, 0);
  }, [shown]);

  const open = (record: RecentRecord) => {
    rememberRecentRecord(scope, record);
    close();
    void router.navigate({ href: record.path });
  };

  if (!searching) {
    // Com uma letra só, nem busca nem lista: a paleta filtra as telas e as ações.
    if (typed.length > 0 || recent.length === 0) {
      return null;
    }
    return (
      <CommandGroup heading="Abertos há pouco">
        {recent.map((record) => (
          <RecordItem
            key={`${record.kind}:${record.id}`}
            record={record}
            icon={HistoryIcon}
            label={record.label}
            onSelect={() => open(record)}
          />
        ))}
      </CommandGroup>
    );
  }

  if (shown === 0) {
    return null;
  }

  return (
    <CommandGroup heading={heading} forceMount>
      {found === 0 ? (
        <CommandItem forceMount disabled value="buscando-registros">
          <LoaderCircleIcon className="animate-spin motion-reduce:animate-none" />
          <span className="text-muted-foreground">Buscando…</span>
        </CommandItem>
      ) : null}
      {groups.flatMap(({ kind, label, hits }) =>
        hits.map((hit) => {
          const record: RecentRecord = {
            kind,
            label,
            id: hit.id,
            title: hit.title,
            subtitle: hit.subtitle ?? undefined,
            path: hit.path,
          };
          return (
            <RecordItem
              key={`${kind}:${hit.id}`}
              record={record}
              icon={icons[kind] ?? FileSearchIcon}
              label={label}
              forceMount
              onSelect={() => open(record)}
            />
          );
        }),
      )}
    </CommandGroup>
  );
}

/** Uma linha de registro na paleta: o ícone, o título com o contexto embaixo e o tipo no fim. */
export function RecordItem({
  record,
  icon: Icon,
  label,
  forceMount,
  onSelect,
}: {
  record: Pick<RecentRecord, "kind" | "id" | "title" | "subtitle">;
  icon: LucideIcon;
  label?: string;
  forceMount?: boolean;
  onSelect: () => void;
}) {
  return (
    <CommandItem
      forceMount={forceMount}
      // O valor leva o título para o filtro de letras achar os abertos há pouco; o tipo e o id desempatam.
      value={`${record.title} ${record.kind}:${record.id}`}
      onSelect={onSelect}
    >
      <Icon />
      <span className="flex min-w-0 flex-col">
        <span className="truncate">{record.title}</span>
        {record.subtitle ? (
          <span className="truncate text-xs text-muted-foreground">{record.subtitle}</span>
        ) : null}
      </span>
      <CommandShortcut className="shrink-0 tracking-normal">{label}</CommandShortcut>
    </CommandItem>
  );
}
