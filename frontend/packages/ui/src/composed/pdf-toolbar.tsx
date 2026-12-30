import {
  DownloadIcon,
  ExternalLinkIcon,
  Maximize2Icon,
  PanelLeftIcon,
  PenLineIcon,
  PrinterIcon,
  RotateCwIcon,
  SearchIcon,
} from "lucide-react";
import type { ReactNode } from "react";
import { Button, buttonVariants } from "@foundation/ui/components/button";
import { Hint } from "@foundation/ui/composed/hint";
import { MoreMenu, PageControl, ZoomControl } from "@foundation/ui/composed/pdf-controls";
import type { PdfDocumentController } from "@foundation/ui/hooks/use-pdf-document";

type PdfToolbarProps = {
  pdf: PdfDocumentController;
  title: string;
  mobile: boolean;
  leading?: ReactNode;
  trailing?: ReactNode;
  openHref: string | false;
  downloadHref?: string;
  panel: boolean;
  onTogglePanel: () => void;
  searching: boolean;
  onToggleSearch: () => void;
  onPrint: () => void;
  onExpand?: () => void;
  onEdit?: () => void;
};

/**
 * A barra do leitor de PDF. No computador, tudo à vista: páginas, zoom, girar, buscar, imprimir, abrir em outra aba
 * e baixar. No celular sobra a busca e o menu "⋯" (a página e o zoom ficam embaixo, ao alcance do polegar).
 */
export function PdfToolbar({
  pdf,
  title,
  mobile,
  leading,
  trailing,
  openHref,
  downloadHref,
  panel,
  onTogglePanel,
  searching,
  onToggleSearch,
  onPrint,
  onExpand,
  onEdit,
}: PdfToolbarProps) {
  const ready = pdf.status === "ready";
  const panelLabel = panel ? "Esconder as páginas" : "Mostrar as páginas";
  const navigable = pdf.pageCount > 1 || pdf.outline.length > 0;

  return (
    <header className="flex items-center gap-1 border-b px-2 py-1.5 pt-[max(0.375rem,env(safe-area-inset-top))] sm:gap-1.5 sm:px-3">
      {!mobile && ready && navigable ? (
        <Hint label={panelLabel}>
          <Button
            variant="ghost"
            size="icon"
            aria-label={panelLabel}
            aria-pressed={panel}
            onClick={onTogglePanel}
          >
            <PanelLeftIcon />
          </Button>
        </Hint>
      ) : null}
      <div className="flex min-w-0 flex-1 items-center gap-2">{leading}</div>

      {ready && !mobile ? (
        <>
          <PageControl pdf={pdf} />
          <ZoomControl pdf={pdf} />
          <Hint label="Girar (R)">
            <Button variant="ghost" size="icon" aria-label="Girar as páginas" onClick={pdf.rotate}>
              <RotateCwIcon />
            </Button>
          </Hint>
        </>
      ) : null}
      {onEdit && !mobile ? (
        <Button variant="outline" size="sm" onClick={onEdit}>
          <PenLineIcon aria-hidden />
          Editar
        </Button>
      ) : null}
      {ready ? (
        <Hint label="Buscar (Ctrl + F)">
          <Button
            variant="ghost"
            size="icon"
            aria-label="Buscar no documento"
            aria-pressed={searching}
            onClick={onToggleSearch}
          >
            <SearchIcon />
          </Button>
        </Hint>
      ) : null}
      {mobile ? (
        <MoreMenu
          openHref={openHref}
          downloadHref={downloadHref}
          onRotate={ready ? pdf.rotate : undefined}
          onPrint={ready ? onPrint : undefined}
          onExpand={onExpand}
          onEdit={onEdit}
        />
      ) : (
        <>
          {ready ? (
            <Hint label="Imprimir (Ctrl + P)">
              <Button
                variant="ghost"
                size="icon"
                aria-label="Imprimir"
                disabled={pdf.printing !== null}
                onClick={onPrint}
              >
                <PrinterIcon />
              </Button>
            </Hint>
          ) : null}
          {openHref ? (
            <Hint label="Abrir em outra aba">
              <a
                href={openHref}
                target="_blank"
                rel="noopener noreferrer"
                aria-label="Abrir em outra aba"
                className={buttonVariants({ variant: "ghost", size: "icon" })}
              >
                <ExternalLinkIcon />
              </a>
            </Hint>
          ) : null}
          {downloadHref ? (
            <Hint label="Baixar">
              <a
                href={downloadHref}
                aria-label={`Baixar ${title}`}
                className={buttonVariants({ variant: "ghost", size: "icon" })}
              >
                <DownloadIcon />
              </a>
            </Hint>
          ) : null}
          {onExpand ? (
            <Hint label="Ampliar">
              <Button variant="ghost" size="icon" aria-label="Ampliar o documento" onClick={onExpand}>
                <Maximize2Icon />
              </Button>
            </Hint>
          ) : null}
        </>
      )}
      {trailing}
    </header>
  );
}
