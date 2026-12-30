import { XIcon } from "lucide-react";
import { useState } from "react";
import { Button } from "@foundation/ui/components/button";
import { PdfOutline } from "@foundation/ui/composed/pdf-outline";
import { PdfThumbnails } from "@foundation/ui/composed/pdf-thumbnails";
import type { PdfDocumentController } from "@foundation/ui/hooks/use-pdf-document";
import { cn } from "@foundation/ui/lib/utils";

type View = "pages" | "outline";

const VIEWS: { id: View; label: string }[] = [
  { id: "pages", label: "Páginas" },
  { id: "outline", label: "Sumário" },
];

type PdfPanelProps = {
  pdf: PdfDocumentController;
  /**
   * No celular o painel cobre o documento (`onClose` fecha, e escolher uma página também); no computador fica ao
   * lado, sempre à vista.
   */
  onClose?: () => void;
  className?: string;
};

/**
 * Por onde se anda no documento: as miniaturas das páginas e, quando o PDF tem, o sumário. Ao lado do documento no
 * computador; por cima dele no celular, com as miniaturas em grade.
 */
export function PdfPanel({ pdf, onClose, className }: PdfPanelProps) {
  const [wanted, setWanted] = useState<View>("pages");
  const hasOutline = pdf.outline.length > 0;
  const view = hasOutline ? wanted : "pages";
  const sheet = onClose !== undefined;
  if (!pdf.document) return null;

  const done = <T,>(action: (value: T) => void) => {
    return (value: T) => {
      action(value);
      onClose?.();
    };
  };

  return (
    <div className={cn("flex min-h-0 flex-col", className)}>
      {hasOutline || sheet ? (
        <div className="flex items-center gap-1 border-b p-1.5">
          {hasOutline ? (
            <div role="tablist" aria-label="Andar pelo documento" className="flex flex-1 gap-1">
              {VIEWS.map(({ id, label }) => (
                <button
                  key={id}
                  type="button"
                  role="tab"
                  aria-selected={view === id}
                  onClick={() => setWanted(id)}
                  className={cn(
                    "flex-1 rounded-md px-2 py-1 text-xs font-medium text-muted-foreground outline-none focus-visible:ring-3 focus-visible:ring-ring/50 pointer-coarse:py-2 pointer-coarse:text-sm",
                    view === id ? "bg-background text-foreground shadow-sm" : "hover:text-foreground",
                  )}
                >
                  {label}
                </button>
              ))}
            </div>
          ) : (
            <p className="flex-1 px-2 text-sm font-medium">Páginas</p>
          )}
          {sheet ? (
            <Button variant="ghost" size="icon-sm" aria-label="Fechar as páginas" onClick={onClose}>
              <XIcon />
            </Button>
          ) : null}
        </div>
      ) : null}
      {view === "outline" ? (
        <PdfOutline items={pdf.outline} onSelect={done(pdf.goToOutline)} className="min-h-0 flex-1" />
      ) : (
        <PdfThumbnails
          document={pdf.document}
          page={pdf.page}
          rotation={pdf.rotation}
          onSelect={done(pdf.goToPage)}
          layout={sheet ? "grid" : "column"}
          className="min-h-0 flex-1"
        />
      )}
    </div>
  );
}
