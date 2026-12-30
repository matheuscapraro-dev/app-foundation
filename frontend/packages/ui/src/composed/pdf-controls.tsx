import {
  ChevronLeftIcon,
  ChevronRightIcon,
  DownloadIcon,
  EllipsisVerticalIcon,
  ExternalLinkIcon,
  LayoutGridIcon,
  Maximize2Icon,
  MinusIcon,
  PenLineIcon,
  PlusIcon,
  PrinterIcon,
  RotateCwIcon,
} from "lucide-react";
import { useState } from "react";
import { Button } from "@foundation/ui/components/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@foundation/ui/components/dropdown-menu";
import { Hint } from "@foundation/ui/composed/hint";
import type { PdfDocumentController } from "@foundation/ui/hooks/use-pdf-document";
import {
  formatScale,
  parsePage,
  PDF_FIT_LABELS,
  PDF_ZOOM_PRESETS,
  type PdfFit,
} from "@foundation/ui/lib/pdf-zoom";

// Os controles da barra do leitor de PDF (página, zoom, menu), separados da montagem do documento.

/** "3 / 12" com o número editável e as setas de página. */
export function PageControl({ pdf, compact = false }: { pdf: PdfDocumentController; compact?: boolean }) {
  const [draft, setDraft] = useState<string | null>(null);
  const commit = () => {
    if (draft !== null) pdf.goToPage(parsePage(draft, pdf.page, pdf.pageCount));
    setDraft(null);
  };
  return (
    <div className="flex items-center gap-0.5">
      {!compact ? (
        <Button
          variant="ghost"
          size="icon-sm"
          aria-label="Página anterior"
          disabled={pdf.page <= 1}
          onClick={() => pdf.goToPage(pdf.page - 1)}
        >
          <ChevronLeftIcon />
        </Button>
      ) : null}
      <label className="flex items-center gap-1 text-sm text-muted-foreground tabular-nums">
        <span className="sr-only">Página</span>
        <input
          inputMode="numeric"
          enterKeyHint="go"
          value={draft ?? String(pdf.page)}
          onFocus={(event) => event.currentTarget.select()}
          onChange={(event) => setDraft(event.target.value.replace(/\D/g, ""))}
          onBlur={commit}
          onKeyDown={(event) => {
            if (event.key === "Enter") {
              event.preventDefault();
              commit();
              event.currentTarget.blur();
            }
          }}
          aria-label={`Página atual, de ${pdf.pageCount}`}
          className="h-7 rounded-md border bg-background text-center text-foreground outline-none focus-visible:ring-3 focus-visible:ring-ring/50 pointer-coarse:h-8"
          style={{ width: `${Math.max(String(pdf.pageCount).length, 1) + 2}ch` }}
        />
        <span aria-hidden>/</span>
        <span>{pdf.pageCount}</span>
      </label>
      {!compact ? (
        <Button
          variant="ghost"
          size="icon-sm"
          aria-label="Próxima página"
          disabled={pdf.page >= pdf.pageCount}
          onClick={() => pdf.goToPage(pdf.page + 1)}
        >
          <ChevronRightIcon />
        </Button>
      ) : null}
    </div>
  );
}

/** − [125% ▾] +: os degraus e a lista com os encaixes e as escalas. */
export function ZoomControl({ pdf }: { pdf: PdfDocumentController }) {
  const value = pdf.fit ?? String(pdf.scale);
  return (
    <div className="flex items-center gap-0.5">
      <Hint label="Afastar (−)">
        <Button variant="ghost" size="icon-sm" aria-label="Afastar" onClick={() => pdf.zoomStep(-1)}>
          <MinusIcon />
        </Button>
      </Hint>
      <DropdownMenu>
        <DropdownMenuTrigger
          render={
            <Button
              variant="ghost"
              size="sm"
              aria-label={`Zoom: ${formatScale(pdf.scale)}`}
              className="min-w-16 tabular-nums"
            />
          }
        >
          {formatScale(pdf.scale)}
        </DropdownMenuTrigger>
        <DropdownMenuContent align="center" className="min-w-48">
          <DropdownMenuRadioGroup
            value={value}
            onValueChange={(next: string) =>
              pdf.setZoom(next in PDF_FIT_LABELS ? (next as PdfFit) : Number(next))
            }
          >
            {(Object.keys(PDF_FIT_LABELS) as PdfFit[]).map((fit) => (
              <DropdownMenuRadioItem key={fit} value={fit}>
                {PDF_FIT_LABELS[fit]}
              </DropdownMenuRadioItem>
            ))}
            <DropdownMenuSeparator />
            {PDF_ZOOM_PRESETS.map((scale) => (
              <DropdownMenuRadioItem key={scale} value={String(scale)} className="tabular-nums">
                {formatScale(scale)}
              </DropdownMenuRadioItem>
            ))}
          </DropdownMenuRadioGroup>
        </DropdownMenuContent>
      </DropdownMenu>
      <Hint label="Aproximar (+)">
        <Button variant="ghost" size="icon-sm" aria-label="Aproximar" onClick={() => pdf.zoomStep(1)}>
          <PlusIcon />
        </Button>
      </Hint>
    </div>
  );
}

/** No celular, a página e o zoom flutuam embaixo, ao alcance do polegar. */
export function MobileControls({ pdf, onPages }: { pdf: PdfDocumentController; onPages?: () => void }) {
  return (
    <div className="pointer-events-none absolute inset-x-0 bottom-[max(0.75rem,env(safe-area-inset-bottom))] z-10 flex justify-center">
      <div className="pointer-events-auto flex items-center gap-1 rounded-full border bg-popover/95 px-2 py-1 text-popover-foreground shadow-lg backdrop-blur">
        {onPages ? (
          <Button variant="ghost" size="icon-sm" aria-label="Ver as páginas" onClick={onPages}>
            <LayoutGridIcon />
          </Button>
        ) : null}
        <PageControl pdf={pdf} compact />
        <span aria-hidden className="mx-1 h-5 w-px bg-border" />
        <Button variant="ghost" size="icon-sm" aria-label="Afastar" onClick={() => pdf.zoomStep(-1)}>
          <MinusIcon />
        </Button>
        <Button
          variant="ghost"
          size="sm"
          aria-label={`Zoom: ${formatScale(pdf.scale)}. Toque para ajustar à largura`}
          onClick={() => pdf.setZoom("page-width")}
          className="min-w-14 px-1 tabular-nums"
        >
          {formatScale(pdf.scale)}
        </Button>
        <Button variant="ghost" size="icon-sm" aria-label="Aproximar" onClick={() => pdf.zoomStep(1)}>
          <PlusIcon />
        </Button>
      </div>
    </div>
  );
}

export function MoreMenu({
  openHref,
  downloadHref,
  onRotate,
  onPrint,
  onExpand,
  onEdit,
}: {
  openHref: string | false;
  downloadHref?: string;
  onRotate?: () => void;
  onPrint?: () => void;
  onExpand?: () => void;
  onEdit?: () => void;
}) {
  return (
    <DropdownMenu>
      <DropdownMenuTrigger render={<Button variant="ghost" size="icon" aria-label="Mais opções" />}>
        <EllipsisVerticalIcon />
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="min-w-52">
        {onEdit ? (
          <DropdownMenuItem onClick={onEdit}>
            <PenLineIcon />
            Editar
          </DropdownMenuItem>
        ) : null}
        {onExpand ? (
          <DropdownMenuItem onClick={onExpand}>
            <Maximize2Icon />
            Ampliar
          </DropdownMenuItem>
        ) : null}
        {onRotate ? (
          <DropdownMenuItem onClick={onRotate}>
            <RotateCwIcon />
            Girar as páginas
          </DropdownMenuItem>
        ) : null}
        {onPrint ? (
          <DropdownMenuItem onClick={onPrint}>
            <PrinterIcon />
            Imprimir
          </DropdownMenuItem>
        ) : null}
        {/* O texto do link é o do item (o Base UI junta os dois). */}
        {openHref ? (
          // eslint-disable-next-line jsx-a11y/anchor-has-content
          <DropdownMenuItem render={<a href={openHref} target="_blank" rel="noopener noreferrer" />}>
            <ExternalLinkIcon />
            Abrir em outra aba
          </DropdownMenuItem>
        ) : null}
        {downloadHref ? (
          // eslint-disable-next-line jsx-a11y/anchor-has-content
          <DropdownMenuItem render={<a href={downloadHref} />}>
            <DownloadIcon />
            Baixar
          </DropdownMenuItem>
        ) : null}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
