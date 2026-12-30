import { PencilIcon } from "lucide-react";
import { useState, type ReactNode } from "react";
import { cn } from "@foundation/ui/lib/utils";

type InlineEditProps = {
  /** O nome do dado (ex.: "Valor"); vira o rótulo do botão de editar para leitores de tela. */
  label: string;
  /** Como o dado aparece quando ninguém está editando. */
  display: ReactNode;
  /** O editor. Recebe `close` para voltar à leitura (depois de salvar ou cancelar). */
  children: (close: () => void) => ReactNode;
  /** Sem permissão para editar: só mostra. */
  readOnly?: boolean;
  className?: string;
};

/**
 * Um dado que se edita no próprio lugar: clicar no valor abre o editor ali mesmo, e salvar ou
 * cancelar volta a mostrar o valor. Quem usa decide o editor (campo de texto, data, seletor) e
 * quando salvar; isto só cuida da troca entre ler e editar.
 */
export function InlineEdit({ label, display, children, readOnly = false, className }: InlineEditProps) {
  const [editing, setEditing] = useState(false);

  if (readOnly) {
    return <div className={cn("min-h-8 py-1.5 text-sm", className)}>{display}</div>;
  }

  if (editing) {
    return <div className={className}>{children(() => setEditing(false))}</div>;
  }

  return (
    <button
      type="button"
      onClick={() => setEditing(true)}
      aria-label={`Editar ${label.toLowerCase()}`}
      className={cn(
        "group/inline-edit -mx-2 flex min-h-8 w-[calc(100%+1rem)] items-center gap-2 rounded-md px-2 py-1.5 text-left text-sm outline-none hover:bg-muted focus-visible:ring-3 focus-visible:ring-ring/50 pointer-coarse:min-h-10",
        className,
      )}
    >
      <span className="min-w-0 flex-1">{display}</span>
      <PencilIcon
        className="size-3.5 shrink-0 text-muted-foreground opacity-0 transition-opacity group-hover/inline-edit:opacity-100 group-focus-visible/inline-edit:opacity-100 pointer-coarse:opacity-60"
        aria-hidden="true"
      />
    </button>
  );
}

/** Uma lista de dados "rótulo: valor", alinhada em duas colunas quando há espaço. */
export function PropertyList({ className, children }: { className?: string; children: ReactNode }) {
  return <dl className={cn("grid gap-x-4 gap-y-1", className)}>{children}</dl>;
}

export function PropertyItem({
  label,
  icon,
  children,
}: {
  label: string;
  icon?: ReactNode;
  children: ReactNode;
}) {
  return (
    <div className="grid grid-cols-[minmax(6.5rem,auto)_1fr] items-start gap-x-3">
      <dt className="flex min-h-8 items-center gap-1.5 text-sm text-muted-foreground pointer-coarse:min-h-10 [&_svg]:size-3.5 [&_svg]:shrink-0">
        {icon}
        {label}
      </dt>
      <dd className="min-w-0">{children}</dd>
    </div>
  );
}
