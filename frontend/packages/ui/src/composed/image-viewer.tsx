import { Dialog as DialogPrimitive } from "@base-ui/react/dialog";
import { ChevronLeftIcon, ChevronRightIcon, DownloadIcon, ExternalLinkIcon, XIcon } from "lucide-react";
import { useEffect, useState, type KeyboardEvent } from "react";
import { Button, buttonVariants } from "@foundation/ui/components/button";
import { Spinner } from "@foundation/ui/components/spinner";
import { overlayMotion } from "@foundation/ui/lib/motion";
import { cn } from "@foundation/ui/lib/utils";
import { Hint } from "@foundation/ui/composed/hint";

export type ViewerImage = {
  /** Chave estável (o id do arquivo). */
  id: string;
  name: string;
  src: string;
  /** O endereço que baixa com o nome original. */
  downloadHref?: string;
};

type ImageViewerProps = {
  images: readonly ViewerImage[];
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** A imagem mostrada. */
  index: number;
  onIndexChange: (index: number) => void;
};

/**
 * As imagens em tela cheia, por cima da página: setas (ou ← →) passam de uma para outra, Esc fecha,
 * e há como baixar ou abrir em outra aba. O fundo é sempre escuro, nos dois temas, para a imagem
 * aparecer com as cores que tem (por isso preto e branco aqui, e não os tokens do tema).
 */
export function ImageViewer({ images, open: wanted, onOpenChange, index, onIndexChange }: ImageViewerProps) {
  const open = wanted && images.length > 0;
  const position = Math.min(Math.max(index, 0), Math.max(images.length - 1, 0));
  const current = open ? images[position]! : null;
  const many = images.length > 1;
  const [loaded, setLoaded] = useState<string | null>(null);

  // Adianta a vizinha, para a troca ser instantânea.
  useEffect(() => {
    if (!open || !many) return;
    const next = images[(position + 1) % images.length];
    if (next) new Image().src = next.src;
  }, [open, many, images, position]);

  const go = (step: number) => onIndexChange((position + step + images.length) % images.length);

  const onKeyDown = (event: KeyboardEvent) => {
    if (!many) return;
    if (event.key === "ArrowRight") {
      event.preventDefault();
      go(1);
    }
    if (event.key === "ArrowLeft") {
      event.preventDefault();
      go(-1);
    }
  };

  return (
    <DialogPrimitive.Root open={open} onOpenChange={onOpenChange}>
      <DialogPrimitive.Portal>
        <DialogPrimitive.Backdrop className={cn("fixed inset-0 z-50 bg-black/90", overlayMotion)} />
        <DialogPrimitive.Popup
          onKeyDown={onKeyDown}
          className={cn("fixed inset-0 z-50 flex flex-col text-white outline-none", overlayMotion)}
        >
          {current ? (
            <>
              {/* Área segura: no app instalado o botão de fechar não fica sob o entalhe. */}
              <header className="flex items-center gap-2 p-3 pt-[max(0.75rem,env(safe-area-inset-top))] pointer-coarse:p-2 pointer-coarse:pt-[max(0.5rem,env(safe-area-inset-top))]">
                <Hint label={current.name}>
                  <DialogPrimitive.Title className="min-w-0 flex-1 truncate text-sm font-medium">
                    {current.name}
                  </DialogPrimitive.Title>
                </Hint>
                {many ? (
                  <span className="shrink-0 text-sm text-white/70 tabular-nums" aria-live="polite">
                    {position + 1} de {images.length}
                  </span>
                ) : null}
                <Hint label="Abrir em outra aba">
                  <a
                    href={current.src}
                    target="_blank"
                    rel="noopener noreferrer"
                    aria-label="Abrir em outra aba"

                    className={cn(
                      buttonVariants({ variant: "ghost", size: "icon" }),
                      "text-white hover:bg-white/10 hover:text-white",
                    )}
                  >
                    <ExternalLinkIcon />
                  </a>
                </Hint>
                {current.downloadHref ? (
                  <Hint label="Baixar">
                    <a
                      href={current.downloadHref}
                      aria-label={`Baixar ${current.name}`}

                      className={cn(
                        buttonVariants({ variant: "ghost", size: "icon" }),
                        "text-white hover:bg-white/10 hover:text-white",
                      )}
                    >
                      <DownloadIcon />
                    </a>
                  </Hint>
                ) : null}
                <DialogPrimitive.Close
                  render={
                    <Button
                      variant="ghost"
                      size="icon"
                      className="text-white hover:bg-white/10 hover:text-white"
                    />
                  }
                >
                  <XIcon />
                  <span className="sr-only">Fechar</span>
                </DialogPrimitive.Close>
              </header>

              {/* Clicar fora da imagem fecha, como em qualquer visualizador; no teclado, é o Esc. */}
              {/* eslint-disable-next-line jsx-a11y/click-events-have-key-events, jsx-a11y/no-static-element-interactions */}
              <div
                className="relative flex min-h-0 flex-1 items-center justify-center px-2 pb-[max(1rem,env(safe-area-inset-bottom))] sm:px-16"
                onClick={(event) => {
                  if (event.target === event.currentTarget) onOpenChange(false);
                }}
              >
                {loaded !== current.id ? (
                  <Spinner className="absolute size-6 text-white/70" aria-hidden="true" />
                ) : null}
                <img
                  key={current.id}
                  src={current.src}
                  alt={current.name}
                  onLoad={() => setLoaded(current.id)}
                  className={cn(
                    "max-h-full max-w-full rounded-md object-contain shadow-2xl transition-opacity",
                    loaded === current.id ? "opacity-100" : "opacity-0",
                  )}
                />
                {many ? (
                  <>
                    <Button
                      variant="ghost"
                      size="icon-lg"
                      aria-label="Imagem anterior"
                      onClick={() => go(-1)}
                      className="absolute left-2 rounded-full bg-black/40 text-white hover:bg-black/60 hover:text-white"
                    >
                      <ChevronLeftIcon />
                    </Button>
                    <Button
                      variant="ghost"
                      size="icon-lg"
                      aria-label="Próxima imagem"
                      onClick={() => go(1)}
                      className="absolute right-2 rounded-full bg-black/40 text-white hover:bg-black/60 hover:text-white"
                    >
                      <ChevronRightIcon />
                    </Button>
                  </>
                ) : null}
              </div>
            </>
          ) : null}
        </DialogPrimitive.Popup>
      </DialogPrimitive.Portal>
    </DialogPrimitive.Root>
  );
}
