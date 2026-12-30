import type { ComponentProps, ReactNode } from "react";
import { useStickyFit } from "@foundation/ui/hooks/use-sticky-fit";
import { cn } from "@foundation/ui/lib/utils";

// Um "registro" é um item que se abre para ver e trabalhar nele inteiro (uma conta, uma
// oportunidade, um contato). As peças daqui montam a tela dele sem saber o que ele é: o mesmo
// conteúdo funciona numa janela grande por cima da lista (`RecordDialog`, em record-dialog.tsx, para
// a página não carregar o código da janela) e numa página própria,
// porque o layout reage ao espaço do registro (`@container/record`), não ao tamanho do aparelho.

/** A moldura do registro: dá o contêiner que o layout de dentro consulta. */
export function RecordLayout({ className, ...props }: ComponentProps<"div">) {
  return (
    <div data-slot="record" className={cn("@container/record grid min-w-0 gap-5", className)} {...props} />
  );
}

type RecordHeaderProps = {
  /** O ícone do tipo de registro (empresa, pessoa, oportunidade). */
  icon?: ReactNode;
  /** O tipo, acima do nome (ex.: "Conta · Empresa"). */
  eyebrow?: ReactNode;
  /** O nome; texto vira o título da tela, ou passe o seu (ex.: um título editável com `RecordTitle`). */
  title: ReactNode;
  /** Situação e números, em linha abaixo do nome (selos, valor, responsável). */
  meta?: ReactNode;
  /** As ações principais, à direita (quebram de linha num espaço estreito). */
  actions?: ReactNode;
  /** O que vem embaixo, na largura toda (ex.: a barra de etapas). */
  children?: ReactNode;
};

export function RecordHeader({ icon, eyebrow, title, meta, actions, children }: RecordHeaderProps) {
  return (
    <header data-slot="record-header" className="grid gap-4">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="flex min-w-0 flex-[1_1_18rem] items-start gap-3">
          {icon ? (
            <span
              aria-hidden="true"
              className="flex size-11 shrink-0 items-center justify-center rounded-xl bg-muted text-muted-foreground [&_svg]:size-5"
            >
              {icon}
            </span>
          ) : null}
          <div className="grid min-w-0 gap-1">
            {eyebrow ? (
              <p className="text-xs font-medium tracking-wide text-muted-foreground uppercase">{eyebrow}</p>
            ) : null}
            {typeof title === "string" ? <RecordTitle>{title}</RecordTitle> : title}
            {meta ? (
              <div className="flex flex-wrap items-center gap-x-3 gap-y-1.5 text-sm text-muted-foreground">
                {meta}
              </div>
            ) : null}
          </div>
        </div>
        {actions ? <div className="flex max-w-full flex-wrap items-center gap-2">{actions}</div> : null}
      </div>
      {children}
    </header>
  );
}

/** O nome do registro como título da tela. Para um título que se edita no lugar, use dentro do editor. */
export function RecordTitle({ className, children, ...props }: ComponentProps<"h1">) {
  return (
    <h1
      data-slot="record-title"
      className={cn(
        "font-heading text-2xl leading-tight font-semibold tracking-tight break-words",
        className,
      )}
      {...props}
    >
      {children}
    </h1>
  );
}

type RecordColumnsProps = {
  /** O trabalho: as abas e o conteúdo de cada uma. */
  main: ReactNode;
  /** Os detalhes, numa coluna à direita que acompanha a rolagem. Estreito, vêm depois. */
  aside?: ReactNode;
  asideLabel?: string;
};

export function RecordColumns({ main, aside, asideLabel = "Detalhes" }: RecordColumnsProps) {
  const asideRef = useStickyFit<HTMLElement>();

  return (
    <div
      data-slot="record-columns"
      className={cn(
        "grid items-start gap-6",
        aside && "@4xl/record:grid-cols-[minmax(0,1fr)_19rem] @6xl/record:grid-cols-[minmax(0,1fr)_22rem]",
      )}
    >
      <div className="grid min-w-0 gap-4">{main}</div>
      {aside ? (
        // Sem rolagem própria: se for mais alta que a área visível, desce com o resto e gruda pelo pé.
        <aside
          ref={asideRef}
          aria-label={asideLabel}
          className="grid min-w-0 gap-4 @4xl/record:sticky @4xl/record:top-[calc(var(--record-sticky-top,var(--app-header-height))+1rem)]"
        >
          {aside}
        </aside>
      ) : null}
    </div>
  );
}

type RecordSectionProps = Omit<ComponentProps<"section">, "title"> & {
  title: string;
  /** Quantos itens a seção tem, ao lado do título. */
  count?: number;
  /** Um atalho no canto (ex.: "Ver todas"). */
  action?: ReactNode;
};

/** Um bloco com título dentro do registro (pessoas, empresa, oportunidades abertas). */
export function RecordSection({ title, count, action, className, children, ...props }: RecordSectionProps) {
  return (
    <section
      data-slot="record-section"
      aria-label={title}
      className={cn("grid gap-3 rounded-xl border bg-card p-4 text-card-foreground", className)}
      {...props}
    >
      {/* Em tela estreita a ação desce de linha em vez de espremer o título. */}
      <div className="flex min-h-7 flex-wrap items-center justify-between gap-2">
        <h2 className="min-w-0 text-sm font-semibold">
          {title}
          {count !== undefined ? (
            <span className="ml-1.5 font-normal text-muted-foreground tabular-nums">{count}</span>
          ) : null}
        </h2>
        {action}
      </div>
      {children}
    </section>
  );
}

/** Os números do registro em faixa: dois por linha no estreito, todos numa linha quando cabe. */
export function RecordStats({ className, ...props }: ComponentProps<"dl">) {
  return (
    <dl
      data-slot="record-stats"
      className={cn(
        "grid grid-cols-2 gap-px overflow-hidden rounded-xl border bg-border @2xl/record:grid-cols-4",
        className,
      )}
      {...props}
    />
  );
}

type RecordStatProps = {
  label: string;
  value: ReactNode;
  /** Uma linha menor sob o número (ex.: o valor somado). */
  hint?: ReactNode;
  tone?: "default" | "success" | "destructive";
};

export function RecordStat({ label, value, hint, tone = "default" }: RecordStatProps) {
  return (
    <div className="grid content-start gap-1 bg-card p-4">
      <dt className="text-xs font-medium text-muted-foreground">{label}</dt>
      <dd
        className={cn(
          "font-heading text-2xl leading-none font-semibold tabular-nums",
          tone === "success" && "text-success",
          tone === "destructive" && "text-destructive",
        )}
      >
        {value}
      </dd>
      {hint ? <dd className="text-xs text-muted-foreground tabular-nums">{hint}</dd> : null}
    </div>
  );
}
