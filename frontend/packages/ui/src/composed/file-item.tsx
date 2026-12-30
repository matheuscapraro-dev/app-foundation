import { CircleAlertIcon, FileIcon } from "lucide-react";
import type { ReactNode } from "react";
import { Spinner } from "@foundation/ui/components/spinner";
import { cn } from "@foundation/ui/lib/utils";
import { Hint } from "@foundation/ui/composed/hint";

export type FileItemStatus = "idle" | "uploading" | "processing" | "error";

type FileItemProps = {
  name: string;
  /** O ícone do tipo; sem ele, um arquivo genérico. */
  icon?: ReactNode;
  /** A linha de baixo: tamanho, quem enviou, quando. */
  meta?: ReactNode;
  status?: FileItemStatus;
  /** De 0 a 100, durante o envio. */
  progress?: number;
  /** O que deu errado, em português, no lugar da linha de baixo. */
  error?: ReactNode;
  /** O nome vira este elemento (um link para abrir o arquivo). */
  renderName?: (name: string) => ReactNode;
  /** Botões à direita (baixar, tirar, cancelar, tentar de novo). */
  actions?: ReactNode;
  className?: string;
};

/**
 * Um arquivo numa lista: ícone, nome (cortado com o nome inteiro no título), a linha de baixo e as
 * ações. Durante o envio, uma barra de progresso que o leitor de tela anuncia; na conferência, um
 * indicador; no erro, a mensagem no lugar da linha de baixo.
 */
export function FileItem({
  name,
  icon,
  meta,
  status = "idle",
  progress,
  error,
  renderName,
  actions,
  className,
}: FileItemProps) {
  const failed = status === "error";

  return (
    <div data-slot="file-item" data-status={status} className={cn("flex items-center gap-3 py-2", className)}>
      <span
        aria-hidden
        className={cn(
          "grid size-9 shrink-0 place-items-center rounded-md bg-muted [&_svg]:size-4",
          failed ? "text-destructive" : "text-muted-foreground",
        )}
      >
        {failed ? <CircleAlertIcon /> : (icon ?? <FileIcon />)}
      </span>
      <span className="grid min-w-0 flex-1 gap-1">
        <Hint label={name}>
          <span className="truncate text-sm font-medium">{renderName ? renderName(name) : name}</span>
        </Hint>
        {status === "uploading" ? (
          <span
            role="progressbar"
            aria-label={`Enviando ${name}`}
            aria-valuemin={0}
            aria-valuemax={100}
            aria-valuenow={Math.round(progress ?? 0)}
            className="h-1.5 overflow-hidden rounded-full bg-muted"
          >
            <span
              className="block h-full rounded-full bg-primary transition-[width]"
              style={{ width: `${Math.max(2, Math.min(100, progress ?? 0))}%` }}
            />
          </span>
        ) : status === "processing" ? (
          <span className="flex items-center gap-1.5 text-xs text-muted-foreground">
            <Spinner aria-hidden className="size-3" />
            Conferindo o arquivo…
          </span>
        ) : failed ? (
          <span role="alert" className="text-xs text-destructive">
            {error}
          </span>
        ) : meta ? (
          <span className="truncate text-xs text-muted-foreground">{meta}</span>
        ) : null}
      </span>
      {actions ? <span className="flex shrink-0 items-center gap-1">{actions}</span> : null}
    </div>
  );
}
