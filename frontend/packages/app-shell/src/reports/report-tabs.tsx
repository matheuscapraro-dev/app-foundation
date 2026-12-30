import { Suspense, type ReactNode } from "react";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@foundation/ui/components/tabs";
import { ComparisonContext } from "./comparison";

export type ReportTabItem<Tab extends string> = {
  value: Tab;
  label: string;
  /** O conteúdo; só o da aba aberta é montado (e baixado, quando é `lazy`). */
  panel: () => ReactNode;
};

type ReportTabsProps<Tab extends string> = {
  tabs: readonly ReportTabItem<Tab>[];
  value: Tab;
  onValueChange: (tab: Tab) => void;
  /** A barra do período e dos filtros, entre as abas e o conteúdo. */
  toolbar: ReactNode;
  /** Com que período os cartões se comparam, para escreverem certo. */
  compare?: "lastYear";
};

/** Uma aba por pergunta, com a barra do relatório embaixo. Só a aba aberta consulta a API. */
export function ReportTabs<Tab extends string>({
  tabs,
  value,
  onValueChange,
  toolbar,
  compare,
}: ReportTabsProps<Tab>) {
  return (
    <Tabs className="grid-cols-1" value={value} onValueChange={(next) => onValueChange(next as Tab)}>
      {/* No celular as abas rolam de lado em vez de alargar a página. */}
      <div className="max-w-full min-w-0 overflow-x-auto">
        <TabsList aria-label="Relatórios">
          {tabs.map((tab) => (
            <TabsTrigger key={tab.value} value={tab.value}>
              {tab.label}
            </TabsTrigger>
          ))}
        </TabsList>
      </div>
      {toolbar}
      <ComparisonContext value={compare === "lastYear" ? "LastYear" : undefined}>
        <Suspense fallback={<ReportSkeleton />}>
          {tabs.map((tab) => (
            <TabsContent key={tab.value} value={tab.value}>
              {tab.value === value ? tab.panel() : null}
            </TabsContent>
          ))}
        </Suspense>
      </ComparisonContext>
    </Tabs>
  );
}

/** A forma de uma aba enquanto ela é baixada: os cartões em cima e o gráfico embaixo. */
function ReportSkeleton() {
  return (
    <div className="grid gap-4" aria-busy="true">
      <div className="grid gap-4 @2xl/page:grid-cols-2 @5xl/page:grid-cols-4">
        {[0, 1, 2, 3].map((item) => (
          <Skeleton key={item} className="h-36 w-full" />
        ))}
      </div>
      <Skeleton className="h-72 w-full" />
    </div>
  );
}
