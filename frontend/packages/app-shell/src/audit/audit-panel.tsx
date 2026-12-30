import { useInfiniteQuery, useQuery } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import { auditSummaryOptions, auditTrailOptions } from "@foundation/app-shell/audit/api";
import { AuditEntries } from "@foundation/app-shell/audit/audit-entries";
import { ActorFilter } from "@foundation/app-shell/audit/audit-filters";
import { auditTabs } from "@foundation/app-shell/audit/operations";
import type { AuditDictionary, AuditTarget } from "@foundation/app-shell/audit/types";
import { Tabs, TabsCount, TabsList, TabsTrigger } from "@foundation/ui/components/tabs";
import { SidePanel, SidePanelBody, SidePanelHeader } from "@foundation/ui/composed/side-panel";

type AuditPanelProps = {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  target: AuditTarget;
  /** O nome do registro, no subtítulo (ex.: "Venda de 200 flanges"). */
  recordName?: string;
  dictionary?: AuditDictionary;
};

const noDictionary: AuditDictionary = {};

/**
 * A gaveta de auditoria de um registro: quem mudou, quando e o quê, dele e do que pertence a ele, em
 * abas (os dados, as notas, os arquivos) e com filtro por pessoa.
 */
export function AuditPanel({
  open,
  onOpenChange,
  target,
  recordName,
  dictionary = noDictionary,
}: AuditPanelProps) {
  return (
    <SidePanel open={open} onOpenChange={onOpenChange}>
      <SidePanelHeader title="Auditoria" description={recordName ?? "Quem mudou, quando e o quê"} />
      <SidePanelBody className="@container/audit">
        {open ? <RecordTrail target={target} dictionary={dictionary} /> : null}
      </SidePanelBody>
    </SidePanel>
  );
}

const dateFormat = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short" });

function RecordTrail({ target, dictionary }: { target: AuditTarget; dictionary: AuditDictionary }) {
  const [tab, setTab] = useState("all");
  const [actorId, setActorId] = useState<string | null>(null);
  // O resumo é do registro inteiro: as abas e as pessoas não mudam quando se escolhe uma delas.
  const summary = useQuery(auditSummaryOptions({ target }));
  const tabs = useMemo(
    () => auditTabs(summary.data?.types ?? [], target.entityType, dictionary),
    [summary.data, target.entityType, dictionary],
  );
  const parts = tabs.find((candidate) => candidate.value === tab)?.types ?? [];
  const trail = useInfiniteQuery(
    auditTrailOptions({
      target,
      filters: { ...(parts.length > 0 ? { parts } : {}), ...(actorId ? { actorId } : {}) },
    }),
  );
  const people = summary.data?.actors ?? [];

  return (
    <div className="grid gap-4">
      {summary.data && summary.data.total > 0 ? (
        <p className="text-sm text-muted-foreground">
          <span className="font-medium text-foreground">{summary.data.total}</span>{" "}
          {summary.data.total === 1 ? "mudança" : "mudanças"}
          {people.length > 1 ? ` · ${people.length} autores` : null}
          {summary.data.first ? ` · desde ${dateFormat.format(new Date(summary.data.first))}` : null}
        </p>
      ) : null}
      {tabs.length > 2 || people.length > 1 ? (
        <div className="grid gap-3">
          {tabs.length > 2 ? (
            <Tabs value={tab} onValueChange={setTab}>
              <TabsList aria-label="Parte do registro">
                {tabs.map((item) => (
                  <TabsTrigger key={item.value} value={item.value}>
                    {item.label}
                    <TabsCount>{item.count}</TabsCount>
                  </TabsTrigger>
                ))}
              </TabsList>
            </Tabs>
          ) : null}
          {people.length > 1 ? (
            <ActorFilter actors={people} value={actorId} onValueChange={setActorId} dictionary={dictionary} />
          ) : null}
        </div>
      ) : null}
      <AuditEntries
        trail={trail}
        recordType={target.entityType}
        dictionary={dictionary}
        {...(tab !== "all" || actorId
          ? { emptyTitle: "Nada com este filtro", emptyDescription: "Escolha outra aba ou outra pessoa." }
          : {})}
      />
    </div>
  );
}
