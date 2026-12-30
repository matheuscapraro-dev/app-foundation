import * as React from "react";
import { useActiveIndicator } from "@foundation/ui/hooks/use-active-indicator";
import { cn } from "@foundation/ui/lib/utils";

// Feito à mão (e não sobre o Tabs do Base UI) porque é leve: entra em telas que já estão no limite de
// tamanho, e o que precisamos é pouco (abas controladas, setas do teclado, painel ligado à aba).

type TabsContextValue = {
  value: string;
  onValueChange: (value: string) => void;
  id: string;
};

const TabsContext = React.createContext<TabsContextValue | null>(null);

function useTabs() {
  const context = React.use(TabsContext);
  if (!context) throw new Error("Tabs: use dentro de <Tabs>");
  return context;
}

const tabId = (id: string, value: string) => `${id}-tab-${value}`;
const panelId = (id: string, value: string) => `${id}-panel-${value}`;

/**
 * Abas de uma tela: cada uma mostra uma parte do mesmo item (visão geral, atividade, conversa).
 * Para leitores de tela é uma lista de abas; as setas trocam de aba (e Home/End vão às pontas), e
 * só o painel da aba escolhida é montado. Para escolher um filtro ou uma forma de ver, use
 * `SegmentedControl`.
 */
function Tabs({
  value,
  onValueChange,
  className,
  ...props
}: Omit<React.ComponentProps<"div">, "onChange"> & {
  value: string;
  onValueChange: (value: string) => void;
}) {
  const id = React.useId();
  const context = React.useMemo(() => ({ value, onValueChange, id }), [value, onValueChange, id]);
  return (
    <TabsContext value={context}>
      <div data-slot="tabs" className={cn("grid min-w-0 gap-4", className)} {...props} />
    </TabsContext>
  );
}

function TabsList({ className, children, ...props }: React.ComponentProps<"div">) {
  const tabs = useTabs();
  const ref = React.useRef<HTMLDivElement>(null);
  // O traço da aba ativa é um só e desliza até a aba escolhida; a aba em si não tem traço.
  const indicator = useActiveIndicator(ref, tabs.value);

  return (
    <div
      ref={ref}
      role="tablist"
      data-slot="tabs-list"
      className={cn(
        // Num espaço estreito as abas rolam para o lado em vez de quebrar de linha.
        "relative flex min-w-0 [scrollbar-width:none] items-stretch gap-1 overflow-x-auto border-b",
        className,
      )}
      {...props}
    >
      {children}
      {indicator ? (
        <span
          aria-hidden="true"
          data-slot="tabs-indicator"
          className="pointer-events-none absolute bottom-0 left-0 h-0.5 rounded-full bg-primary transition-[translate,width] duration-(--duration-normal)"
          style={{ translate: `${indicator.left}px`, width: indicator.width }}
        />
      ) : null}
    </div>
  );
}

/** As setas trocam de aba e levam o foco junto, dando a volta nas pontas; Home e End vão às pontas. */
function moveFocus(event: React.KeyboardEvent<HTMLButtonElement>, select: (value: string) => void) {
  const tabs = Array.from(
    event.currentTarget.parentElement?.querySelectorAll<HTMLButtonElement>('[role="tab"]') ?? [],
  );
  const index = tabs.indexOf(event.currentTarget);
  const next =
    event.key === "ArrowRight"
      ? (index + 1) % tabs.length
      : event.key === "ArrowLeft"
        ? (index - 1 + tabs.length) % tabs.length
        : event.key === "Home"
          ? 0
          : event.key === "End"
            ? tabs.length - 1
            : -1;
  if (index < 0 || next < 0) return;
  event.preventDefault();
  tabs[next]!.focus();
  select(tabs[next]!.dataset.value!);
}

function TabsTrigger({ value, className, ...props }: React.ComponentProps<"button"> & { value: string }) {
  const tabs = useTabs();
  const active = tabs.value === value;

  return (
    <button
      type="button"
      role="tab"
      id={tabId(tabs.id, value)}
      aria-selected={active}
      aria-controls={panelId(tabs.id, value)}
      tabIndex={active ? 0 : -1}
      data-slot="tabs-trigger"
      data-value={value}
      data-active={active ? "" : undefined}
      onClick={() => tabs.onValueChange(value)}
      onKeyDown={(event) => moveFocus(event, tabs.onValueChange)}
      className={cn(
        "inline-flex h-10 shrink-0 items-center gap-1.5 rounded-t-md px-3 text-sm font-medium whitespace-nowrap text-muted-foreground transition-colors outline-none hover:text-foreground focus-visible:ring-3 focus-visible:ring-ring/50 pointer-coarse:h-11 data-active:text-foreground [&_svg]:size-4 [&_svg]:shrink-0",
        className,
      )}
      {...props}
    />
  );
}

function TabsContent({ value, className, ...props }: React.ComponentProps<"div"> & { value: string }) {
  const tabs = useTabs();
  if (tabs.value !== value) return null;

  return (
    <div
      role="tabpanel"
      id={panelId(tabs.id, value)}
      aria-labelledby={tabId(tabs.id, value)}
      data-slot="tabs-content"
      // O painel novo surge em vez de trocar seco (monta a cada troca de aba).
      className={cn(
        "min-w-0 transition-opacity duration-(--duration-fast) outline-none starting:opacity-0",
        className,
      )}
      {...props}
    />
  );
}

/** O número ao lado do nome da aba (ex.: quantas oportunidades). */
function TabsCount({ className, ...props }: React.ComponentProps<"span">) {
  return (
    <span
      data-slot="tabs-count"
      className={cn("rounded-full bg-muted px-1.5 text-xs leading-5 font-medium tabular-nums", className)}
      {...props}
    />
  );
}

export { Tabs, TabsContent, TabsCount, TabsList, TabsTrigger };
