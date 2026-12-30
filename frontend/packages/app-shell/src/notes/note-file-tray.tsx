import { CircleAlertIcon, RotateCcwIcon, XIcon } from "lucide-react";
import { Button } from "@foundation/ui/components/button";
import { Spinner } from "@foundation/ui/components/spinner";
import { cn } from "@foundation/ui/lib/utils";
import { fileKindIcon } from "@foundation/app-shell/files/file-kind-icon";
import { formatFileSize } from "@foundation/app-shell/files/model";
import type { NoteFile } from "@foundation/app-shell/notes/use-note-files";
import { Hint } from "@foundation/ui/composed/hint";

/**
 * Os arquivos da nota que está sendo escrita: imagem em miniatura, o resto com ícone e nome. Cada
 * um mostra o andamento (barra enquanto sobe; aviso e "tentar de novo" se falhou) e sai pelo X.
 */
export function NoteFileTray({
  files,
  onRemove,
  onRetry,
}: {
  files: readonly NoteFile[];
  onRemove: (key: string) => void;
  onRetry: (key: string) => void;
}) {
  if (files.length === 0) return null;

  return (
    <ul aria-label="Arquivos da nota" className="flex flex-wrap gap-2 px-1">
      {files.map((file) => (
        <li key={file.key}>
          <FileChip file={file} onRemove={() => onRemove(file.key)} onRetry={() => onRetry(file.key)} />
        </li>
      ))}
    </ul>
  );
}

function FileChip({
  file,
  onRemove,
  onRetry,
}: {
  file: NoteFile;
  onRemove: () => void;
  onRetry: () => void;
}) {
  const name = file.file.name;
  const failed = file.status === "error";
  const sending = !failed && file.status !== "ready";
  const status = failed
    ? `não enviado: ${file.error ?? "falhou"}`
    : sending
      ? file.status === "uploading"
        ? `enviando, ${file.progress}%`
        : "enviando"
      : "pronto";

  return (
    <Hint label={failed ? file.error : name}>
      <div
        className={cn(
          "group relative flex items-center gap-2 overflow-hidden rounded-md border bg-background text-sm",
          failed && "border-destructive/50",
          file.previewUrl ? "size-20" : "h-12 max-w-64 pr-1 pl-2",
        )}
      >
        {file.previewUrl ? (
          <img
            src={file.previewUrl}
            alt=""
            className={cn("size-full object-cover", sending && "opacity-60")}
          />
        ) : (
          <>
            <span
              aria-hidden="true"
              className={cn("shrink-0 [&_svg]:size-4", failed ? "text-destructive" : "text-muted-foreground")}
            >
              {failed ? <CircleAlertIcon /> : fileKindIcon(file.file.type, name)}
            </span>
            <span className="grid min-w-0">
              <span className="truncate font-medium">{name}</span>
              <span className={cn("truncate text-xs", failed ? "text-destructive" : "text-muted-foreground")}>
                {failed ? file.error : formatFileSize(file.size ?? file.file.size)}
              </span>
            </span>
          </>
        )}

        {/* O nome e o estado para o leitor de tela, sem repetir o que já está escrito. */}
        <span className="sr-only">
          {name}, {status}
        </span>

        {sending ? (
          file.status === "uploading" && file.progress > 0 ? (
            <span aria-hidden="true" className="absolute inset-x-0 bottom-0 h-1 bg-muted">
              <span
                className="block h-full bg-primary transition-[width]"
                style={{ width: `${file.progress}%` }}
              />
            </span>
          ) : (
            <Spinner
              aria-hidden="true"
              className={cn(file.previewUrl ? "absolute inset-0 m-auto" : "shrink-0")}
            />
          )
        ) : null}

        {failed && file.previewUrl ? (
          <CircleAlertIcon aria-hidden="true" className="absolute inset-0 m-auto size-6 text-destructive" />
        ) : null}

        <div className={cn("flex shrink-0", file.previewUrl && "absolute top-0.5 right-0.5 gap-0.5")}>
          {failed ? (
            <Button
              type="button"
              size="icon-xs"
              variant={file.previewUrl ? "secondary" : "ghost"}
              aria-label={`Tentar de novo ${name}`}
              onClick={onRetry}
            >
              <RotateCcwIcon />
            </Button>
          ) : null}
          <Button
            type="button"
            size="icon-xs"
            variant={file.previewUrl ? "secondary" : "ghost"}
            aria-label={sending ? `Cancelar o envio de ${name}` : `Tirar ${name}`}
            onClick={onRemove}
          >
            <XIcon />
          </Button>
        </div>
      </div>
    </Hint>
  );
}
