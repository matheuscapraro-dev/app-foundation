import { Dialog as DialogPrimitive } from "@base-ui/react/dialog";
import { ChevronLeftIcon, ChevronRightIcon, XIcon } from "lucide-react";
import { useRef } from "react";
import { Button } from "@foundation/ui/components/button";
import { Hint } from "@foundation/ui/composed/hint";
import { PdfDocument } from "@foundation/ui/composed/pdf-document";
import { isHandledEscape } from "@foundation/ui/lib/handled-escape";
import { dialogMotion, overlayMotion } from "@foundation/ui/lib/motion";
import { cn } from "@foundation/ui/lib/utils";

export type ViewerPdf = {
  /** Chave estável (o id do arquivo). */
  id: string;
  name: string;
  /** O endereço que abre o PDF (não o de baixar). */
  src: string;
  /** O endereço que baixa com o nome original. */
  downloadHref?: string;
  /** "Abrir em outra aba": o padrão é `src`; `false` esconde (quando `src` sempre baixa). */
  openHref?: string | false;
  /** Põe "Editar" na barra: o app fecha o leitor e abre o `PdfEditor` deste arquivo. */
  onEdit?: () => void;
};

type PdfViewerProps = {
  files: readonly ViewerPdf[];
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** O PDF mostrado. */
  index?: number;
  onIndexChange?: (index: number) => void;
};

/**
 * O PDF numa janela que ocupa a tela (quase toda, no computador), por cima da página: o leitor completo do
 * `PdfDocument`, com o nome do arquivo no topo e, havendo mais de um, as setas para passar aos outros sem fechar.
 * Esc fecha (depois de fechar a busca, se estiver aberta).
 *
 * É pesado: no app, carregue sob demanda (`lazyOverlay`). A mesma API do `ImageViewer`.
 */
export function PdfViewer({ files, open: wanted, onOpenChange, index = 0, onIndexChange }: PdfViewerProps) {
  const open = wanted && files.length > 0;
  const position = Math.min(Math.max(index, 0), Math.max(files.length - 1, 0));
  const current = open ? files[position]! : null;
  const many = files.length > 1 && onIndexChange !== undefined;
  const popup = useRef<HTMLDivElement | null>(null);

  const go = (step: number) => {
    const target = position + step;
    if (target >= 0 && target < files.length) onIndexChange?.(target);
  };

  return (
    <DialogPrimitive.Root
      open={open}
      onOpenChange={(next, details) => {
        if (!next && isHandledEscape(details.event)) return;
        onOpenChange(next);
      }}
    >
      <DialogPrimitive.Portal>
        <DialogPrimitive.Backdrop className={cn("fixed inset-0 z-50 bg-black/60", overlayMotion)} />
        <DialogPrimitive.Popup
          ref={popup}
          // O foco entra na janela, e não no primeiro botão da barra: dali passa para as páginas, que é onde o
          // teclado serve (setas, Page Down). Se o documento já abriu quando o foco chega, vai direto.
          initialFocus={() => popup.current}
          onFocus={(event) => {
            if (event.target !== event.currentTarget) return;
            event.currentTarget
              .querySelector<HTMLElement>('[role="document"][aria-busy="false"]')
              ?.focus({ preventScroll: true });
          }}
          className={cn(
            "fixed inset-0 z-50 flex flex-col overflow-hidden bg-background shadow-xl outline-none sm:inset-3 sm:rounded-xl sm:ring-1 sm:ring-foreground/10 lg:inset-5",
            dialogMotion,
          )}
        >
          {current ? (
            <PdfDocument
              key={current.id}
              src={current.src}
              title={current.name}
              downloadHref={current.downloadHref}
              openHref={current.openHref ?? current.src}
              onEdit={current.onEdit}
              className="h-full"
              leading={
                <>
                  <Hint label={current.name}>
                    <DialogPrimitive.Title className="min-w-0 truncate text-sm font-medium sm:text-base">
                      {current.name}
                    </DialogPrimitive.Title>
                  </Hint>
                  {many ? (
                    <div className="flex shrink-0 items-center gap-0.5">
                      <Button
                        variant="ghost"
                        size="icon-sm"
                        aria-label="Arquivo anterior"
                        disabled={position === 0}
                        onClick={() => go(-1)}
                      >
                        <ChevronLeftIcon />
                      </Button>
                      <span className="text-xs text-muted-foreground tabular-nums" aria-live="polite">
                        {position + 1} de {files.length}
                      </span>
                      <Button
                        variant="ghost"
                        size="icon-sm"
                        aria-label="Próximo arquivo"
                        disabled={position === files.length - 1}
                        onClick={() => go(1)}
                      >
                        <ChevronRightIcon />
                      </Button>
                    </div>
                  ) : null}
                </>
              }
              trailing={
                <DialogPrimitive.Close render={<Button variant="ghost" size="icon" />}>
                  <XIcon />
                  <span className="sr-only">Fechar</span>
                </DialogPrimitive.Close>
              }
            />
          ) : null}
        </DialogPrimitive.Popup>
      </DialogPrimitive.Portal>
    </DialogPrimitive.Root>
  );
}
