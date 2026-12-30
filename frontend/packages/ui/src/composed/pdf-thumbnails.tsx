import type { PDFDocumentProxy } from "pdfjs-dist";
import { useEffect, useRef, useState, type RefObject } from "react";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { cn } from "@foundation/ui/lib/utils";

const THUMB_WIDTH = 112;

type PdfThumbnailsProps = {
  document: PDFDocumentProxy;
  page: number;
  rotation: number;
  onSelect: (page: number) => void;
  /** Em coluna, ao lado do documento; em grade, quando o painel ocupa a tela (celular). */
  layout?: "column" | "grid";
  className?: string;
};

/**
 * As miniaturas das páginas, ao lado do documento. Cada uma só é desenhada quando aparece na lista, e a da página
 * atual acompanha a leitura (rola para a vista e fica marcada).
 */
export function PdfThumbnails({
  document,
  page,
  rotation,
  onSelect,
  layout = "column",
  className,
}: PdfThumbnailsProps) {
  const list = useRef<HTMLOListElement | null>(null);

  useEffect(() => {
    const current = list.current?.querySelector<HTMLElement>(`[data-page="${page}"]`);
    current?.scrollIntoView({ block: "nearest" });
  }, [page]);

  return (
    <nav aria-label="Páginas" className={cn("overflow-y-auto overscroll-contain", className)}>
      <ol
        ref={list}
        className={cn(
          "gap-3 p-3",
          layout === "grid"
            ? "grid grid-cols-[repeat(auto-fill,minmax(7.5rem,1fr))] justify-items-center"
            : "flex flex-col items-center",
        )}
      >
        {Array.from({ length: document.numPages }, (_, index) => index + 1).map((number) => (
          <li key={number} data-page={number}>
            <button
              type="button"
              onClick={() => onSelect(number)}
              aria-label={`Página ${number}`}
              aria-current={number === page ? "page" : undefined}
              className="group flex flex-col items-center gap-1.5 rounded-md p-1 outline-none focus-visible:ring-3 focus-visible:ring-ring/50"
            >
              <Thumbnail document={document} number={number} rotation={rotation} root={list} />
              <span
                className={cn(
                  "rounded px-1.5 text-xs text-muted-foreground tabular-nums",
                  number === page && "bg-primary text-primary-foreground",
                )}
              >
                {number}
              </span>
            </button>
          </li>
        ))}
      </ol>
    </nav>
  );
}

function Thumbnail({
  document,
  number,
  rotation,
  root,
}: {
  document: PDFDocumentProxy;
  number: number;
  rotation: number;
  root: RefObject<HTMLOListElement | null>;
}) {
  const canvas = useRef<HTMLCanvasElement | null>(null);
  const [visible, setVisible] = useState(false);
  const [drawn, setDrawn] = useState(false);

  useEffect(() => {
    const element = canvas.current;
    if (!element || visible) return;
    const observer = new IntersectionObserver(
      ([entry]) => {
        if (entry?.isIntersecting) setVisible(true);
      },
      { root: root.current?.parentElement ?? null, rootMargin: "400px 0px" },
    );
    observer.observe(element);
    return () => observer.disconnect();
  }, [root, visible]);

  useEffect(() => {
    const element = canvas.current;
    if (!element || !visible) return;
    let cancelled = false;
    let task: { cancel: () => void; promise: Promise<void> } | null = null;
    void (async () => {
      try {
        const page = await document.getPage(number);
        if (cancelled) return;
        const base = page.getViewport({ scale: 1, rotation: (page.rotate + rotation) % 360 });
        const ratio = Math.min(window.devicePixelRatio || 1, 2);
        const viewport = page.getViewport({
          scale: (THUMB_WIDTH / base.width) * ratio,
          rotation: (page.rotate + rotation) % 360,
        });
        element.width = Math.floor(viewport.width);
        element.height = Math.floor(viewport.height);
        element.style.width = `${THUMB_WIDTH}px`;
        element.style.height = `${Math.floor(viewport.height / ratio)}px`;
        task = page.render({ canvas: element, viewport });
        await task.promise;
        if (!cancelled) setDrawn(true);
      } catch {
        // Página que não desenha fica com o espaço reservado; o documento em si continua legível.
      }
    })();
    return () => {
      cancelled = true;
      task?.cancel();
    };
  }, [document, number, rotation, visible]);

  return (
    <span
      className={cn(
        "relative block overflow-hidden rounded-sm bg-white shadow-sm ring-1 ring-foreground/10 transition-shadow",
        "group-hover:ring-foreground/30 group-aria-[current=page]:ring-2 group-aria-[current=page]:ring-primary",
      )}
      style={{ width: THUMB_WIDTH, minHeight: drawn ? undefined : Math.round(THUMB_WIDTH * 1.3) }}
    >
      {!drawn ? <Skeleton className="absolute inset-0 rounded-none" aria-hidden /> : null}
      <canvas ref={canvas} aria-hidden className="block" />
    </span>
  );
}
