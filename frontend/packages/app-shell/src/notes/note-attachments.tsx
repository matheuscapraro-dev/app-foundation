import { DownloadIcon } from "lucide-react";
import { useState } from "react";
import { buttonVariants } from "@foundation/ui/components/button";
import { cn } from "@foundation/ui/lib/utils";
import { lazyOverlay } from "@foundation/app-shell/components/lazy-overlay";
import { fileKindIcon } from "@foundation/app-shell/files/file-kind-icon";
import { formatFileSize } from "@foundation/app-shell/files/model";
import { noteFileUrl as fileUrl, useNotesSource } from "@foundation/app-shell/notes/api";
import type { NoteFileItem } from "@foundation/app-shell/notes/types";
import { Hint } from "@foundation/ui/composed/hint";

const ImageViewer = lazyOverlay(() =>
  import("@foundation/ui/composed/image-viewer").then((module) => module.ImageViewer),
);

const PdfViewer = lazyOverlay(() =>
  import("@foundation/ui/composed/pdf-viewer").then((module) => module.PdfViewer),
);

const isImage = (file: NoteFileItem) => file.contentType.startsWith("image/");
const isPdf = (file: NoteFileItem) => file.contentType === "application/pdf";

/**
 * Os arquivos que vieram numa nota: as imagens em miniatura (um clique abre em tela cheia, passando
 * de uma para outra), os PDFs abrem no leitor dentro do app e o resto vem como cartões com o tipo, o
 * tamanho e o botão de baixar.
 */
export function NoteAttachments({
  noteId,
  files,
  className,
}: {
  noteId: string;
  files: readonly NoteFileItem[];
  className?: string;
}) {
  const [viewing, setViewing] = useState({ open: false, index: 0 });
  const [reading, setReading] = useState({ open: false, index: 0 });
  const { api } = useNotesSource();
  const noteFileUrl = (id: string, fileId: string, inline = true) => fileUrl(id, fileId, inline, api);
  if (files.length === 0) return null;
  const images = files.filter(isImage);
  const others = files.filter((file) => !isImage(file));
  const pdfs = others.filter(isPdf);

  return (
    <div className={cn("grid gap-2", className)}>
      {images.length > 0 ? (
        <ul aria-label="Imagens da nota" className="flex flex-wrap gap-2">
          {images.map((file, index) => (
            <li key={file.id} className="max-w-full">
              <button
                type="button"
                onClick={() => setViewing({ open: true, index })}
                onPointerEnter={ImageViewer.preload}
                onFocus={ImageViewer.preload}
                className="block cursor-zoom-in overflow-hidden rounded-md border bg-muted outline-none hover:opacity-90 focus-visible:ring-3 focus-visible:ring-ring/50"
              >
                <img
                  src={noteFileUrl(noteId, file.id)}
                  alt={file.fileName}
                  loading="lazy"
                  className={cn(
                    "object-cover",
                    images.length === 1 ? "max-h-48 w-auto max-w-[min(100%,20rem)]" : "size-24",
                  )}
                />
                <span className="sr-only"> (ver em tela cheia)</span>
              </button>
            </li>
          ))}
        </ul>
      ) : null}

      {others.length > 0 ? (
        <ul aria-label="Arquivos da nota" className="grid gap-1.5 @md/page:grid-cols-2">
          {others.map((file) => (
            <li
              key={file.id}
              className="flex min-w-0 items-center gap-2 rounded-md border bg-card px-2 py-1.5"
            >
              <span aria-hidden="true" className="shrink-0 text-muted-foreground [&_svg]:size-4">
                {fileKindIcon(file.contentType, file.fileName)}
              </span>
              <span className="grid min-w-0 flex-1">
                <Hint label={file.fileName}>
                  {isPdf(file) ? (
                    <button
                      type="button"
                      onClick={() => setReading({ open: true, index: pdfs.indexOf(file) })}
                      onPointerEnter={PdfViewer.preload}
                      onFocus={PdfViewer.preload}
                      className="truncate text-left text-sm font-medium outline-none hover:underline focus-visible:underline"
                    >
                      {file.fileName}
                      <span className="sr-only"> (ler no app)</span>
                    </button>
                  ) : (
                    <a
                      href={noteFileUrl(noteId, file.id, file.inline)}
                      target={file.inline ? "_blank" : undefined}
                      rel="noopener noreferrer"
                      className="truncate text-sm font-medium hover:underline focus-visible:underline"
                    >
                      {file.fileName}
                      {file.inline ? <span className="sr-only"> (abre em outra aba)</span> : null}
                    </a>
                  )}
                </Hint>
                <span className="text-xs text-muted-foreground">{formatFileSize(file.size)}</span>
              </span>
              <a
                href={noteFileUrl(noteId, file.id, false)}
                aria-label={`Baixar ${file.fileName}`}
                className={buttonVariants({ variant: "ghost", size: "icon-sm" })}
              >
                <DownloadIcon />
              </a>
            </li>
          ))}
        </ul>
      ) : null}

      <ImageViewer
        images={images.map((file) => ({
          id: file.id,
          name: file.fileName,
          src: noteFileUrl(noteId, file.id),
          downloadHref: noteFileUrl(noteId, file.id, false),
        }))}
        open={viewing.open}
        onOpenChange={(open) => setViewing((current) => ({ ...current, open }))}
        index={viewing.index}
        onIndexChange={(index) => setViewing((current) => ({ ...current, index }))}
      />
      <PdfViewer
        files={pdfs.map((file) => ({
          id: file.id,
          name: file.fileName,
          src: noteFileUrl(noteId, file.id),
          downloadHref: noteFileUrl(noteId, file.id, false),
        }))}
        open={reading.open}
        onOpenChange={(open) => setReading((current) => ({ ...current, open }))}
        index={reading.index}
        onIndexChange={(index) => setReading((current) => ({ ...current, index }))}
      />
    </div>
  );
}
