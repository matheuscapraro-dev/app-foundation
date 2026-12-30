import { useState } from "react";
import { ArrowLeftIcon, SearchIcon } from "lucide-react";
import { Button } from "@foundation/ui/components/button";
import { InputGroup, InputGroupAddon, InputGroupInput } from "@foundation/ui/components/input-group";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@foundation/ui/components/tabs";
import { SidePanel, SidePanelBody, SidePanelHeader } from "@foundation/ui/composed/side-panel";
import { useIsMobile } from "@foundation/ui/hooks/use-mobile";
import { HelpArticle } from "@foundation/app-shell/help/help-article";
import { HelpEntryList } from "@foundation/app-shell/help/help-entry-list";
import {
  entriesForRoute,
  glossary,
  hasUnseenNews,
  news,
  searchHelp,
  type HelpArticleContent,
  type HelpEntry,
  type TourStep,
} from "@foundation/app-shell/help/model";

type HelpPanelProps = {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** O índice já filtrado pelo que a pessoa pode ver (`visibleEntries`). */
  entries: readonly HelpEntry[];
  /** O id da rota atual, como no roteador ("/deals/$dealId"): escolhe "Nesta tela". */
  routeId: string;
  /** O artigo aberto; `null` mostra o início da ajuda. */
  articleId: string | null;
  onArticleChange: (id: string | null) => void;
  loadArticle: (id: string) => Promise<HelpArticleContent>;
  /** Vai a uma tela do app. No celular o painel fecha antes (ele cobre a tela). */
  onNavigate: (href: string) => void;
  /** Começa o passeio "Mostrar como". O painel fecha antes, para a tela ficar à vista. */
  onStartTour?: (steps: TourStep[]) => void;
  /** O dia da última novidade que a pessoa viu, e o aviso de que viu as de agora. */
  lastSeenNews?: string | null;
  onNewsSeen?: (date: string) => void;
};

type Tab = "here" | "tasks" | "terms" | "news";

/**
 * A ajuda do app num painel ao lado: no monitor a tela continua usável enquanto a pessoa lê (não é
 * modal), no celular é uma gaveta. O início mostra o que vale para a tela atual, todas as tarefas, o
 * glossário e as novidades, com uma busca por cima; cada artigo abre no próprio painel, com
 * "Voltar". O conteúdo (índice e artigos) é do app.
 */
export function HelpPanel({
  open,
  onOpenChange,
  entries,
  routeId,
  articleId,
  onArticleChange,
  loadArticle,
  onNavigate,
  onStartTour,
  lastSeenNews,
  onNewsSeen,
}: HelpPanelProps) {
  const isMobile = useIsMobile();
  const [query, setQuery] = useState("");
  const [tab, setTab] = useState<Tab>("here");
  // Os artigos de onde a pessoa veio, para o "Voltar" refazer o caminho.
  const [trail, setTrail] = useState<(string | null)[]>([]);

  const entry = articleId ? entries.find((candidate) => candidate.id === articleId) : undefined;
  const here = entriesForRoute(entries, routeId);
  const results = searchHelp(entries, query);
  const latestNews = news(entries);
  const unseen = hasUnseenNews(entries, lastSeenNews);

  const openArticle = (id: string) => {
    setTrail((current) => [...current, articleId]);
    onArticleChange(id);
  };
  const goBack = () => {
    setTrail((current) => current.slice(0, -1));
    onArticleChange(trail.at(-1) ?? null);
  };
  const navigate = (href: string) => {
    if (isMobile) {
      onOpenChange(false);
    }
    onNavigate(href);
  };
  const changeTab = (value: string) => {
    setTab(value as Tab);
    if (value === "news" && latestNews[0]?.date) {
      onNewsSeen?.(latestNews[0].date);
    }
  };

  return (
    <SidePanel open={open} onOpenChange={onOpenChange} modal={false}>
      <SidePanelHeader title="Ajuda" description="O que é cada coisa e como fazer, sem sair da tela." />
      <SidePanelBody className="gap-4">
        {entry ? (
          <>
            <Button variant="ghost" size="sm" className="-ml-2 self-start" onClick={goBack}>
              <ArrowLeftIcon data-icon="inline-start" />
              Voltar
            </Button>
            <HelpArticle
              key={entry.id}
              entry={entry}
              loadArticle={loadArticle}
              onOpenArticle={openArticle}
              onNavigate={navigate}
              onStartTour={
                onStartTour
                  ? (steps) => {
                      onOpenChange(false);
                      onStartTour(steps);
                    }
                  : undefined
              }
            />
          </>
        ) : (
          <>
            <InputGroup>
              <InputGroupAddon>
                <SearchIcon />
              </InputGroupAddon>
              <InputGroupInput
                type="search"
                value={query}
                onChange={(event) => setQuery(event.target.value)}
                placeholder="O que você quer saber?"
                aria-label="Buscar na ajuda"
              />
            </InputGroup>
            {query.trim() ? (
              <HelpEntryList
                entries={results}
                onOpen={openArticle}
                showKind
                empty="Nada encontrado. Tente outra palavra, como o nome do botão ou da tela."
              />
            ) : (
              <Tabs value={tab} onValueChange={changeTab}>
                <TabsList aria-label="Partes da ajuda">
                  <TabsTrigger value="here">Nesta tela</TabsTrigger>
                  <TabsTrigger value="tasks">Como fazer</TabsTrigger>
                  <TabsTrigger value="terms">Glossário</TabsTrigger>
                  <TabsTrigger value="news">
                    Novidades
                    {unseen ? (
                      <span className="ml-1 size-1.5 rounded-full bg-primary" aria-label="(há novidade)" />
                    ) : null}
                  </TabsTrigger>
                </TabsList>
                <TabsContent value="here" className="flex flex-col gap-4 pt-4">
                  {here.screen ? (
                    <HelpEntryList entries={[here.screen]} onOpen={openArticle} empty="" />
                  ) : null}
                  <section className="flex flex-col gap-2" aria-labelledby="help-here-tasks">
                    <h3 id="help-here-tasks" className="text-xs font-medium text-muted-foreground">
                      Como fazer aqui
                    </h3>
                    <HelpEntryList
                      entries={here.tasks}
                      onOpen={openArticle}
                      empty="Nenhuma tarefa ligada a esta tela. Veja todas em Como fazer."
                    />
                  </section>
                </TabsContent>
                <TabsContent value="tasks" className="pt-4">
                  <HelpEntryList
                    entries={entries
                      .filter((candidate) => candidate.kind === "tasks")
                      .sort((left, right) => left.title.localeCompare(right.title, "pt-BR"))}
                    onOpen={openArticle}
                    empty="Ainda não há tarefas descritas."
                  />
                </TabsContent>
                <TabsContent value="terms" className="pt-4">
                  <HelpEntryList
                    entries={glossary(entries)}
                    onOpen={openArticle}
                    empty="O glossário está vazio."
                  />
                </TabsContent>
                <TabsContent value="news" className="pt-4">
                  <HelpEntryList
                    entries={latestNews}
                    onOpen={openArticle}
                    showDate
                    empty="Nada novo por aqui."
                  />
                </TabsContent>
              </Tabs>
            )}
          </>
        )}
      </SidePanelBody>
    </SidePanel>
  );
}
