import { useCallback, useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { Spinner } from "@foundation/ui/components/spinner";
import { MobileControls } from "@foundation/ui/composed/pdf-controls";
import { PdfPanel } from "@foundation/ui/composed/pdf-panel";
import { PdfSearchBar } from "@foundation/ui/composed/pdf-search-bar";
import { PdfError, PdfLoading, PdfNotice, PdfPasswordForm } from "@foundation/ui/composed/pdf-states";
import { PdfToolbar } from "@foundation/ui/composed/pdf-toolbar";
import { useHandledEscape } from "@foundation/ui/hooks/use-handled-escape";
import { useIsMobile } from "@foundation/ui/hooks/use-mobile";
import { usePdfDocument } from "@foundation/ui/hooks/use-pdf-document";
import { PDF_PRINT_MAX_PAGES } from "@foundation/ui/lib/pdf-print";
import { cn } from "@foundation/ui/lib/utils";

export type PdfDocumentProps = {
  /** O endereço do PDF (para abrir na página, não o de baixar). */
  src: string;
  /** O nome do arquivo: rótulo do documento para leitor de tela e nas mensagens. */
  title: string;
  /** O endereço que baixa com o nome original. */
  downloadHref?: string;
  /**
   * O endereço de "Abrir em outra aba" (o leitor do navegador). O padrão é `src`; `false` esconde a opção, para o
   * endereço que o servidor sempre entrega como download.
   */
  openHref?: string | false;
  /** O que vem no começo da barra (o título, numa janela). */
  leading?: ReactNode;
  /** O que vem no fim da barra (o botão de fechar, numa janela). */
  trailing?: ReactNode;
  /** As miniaturas abertas de início no computador, quando há mais de uma página. Padrão: sim. */
  defaultThumbnails?: boolean;
  /**
   * Para o leitor que fica dentro de uma tela: põe "Ampliar" na barra, e o app abre o mesmo PDF na janela
   * (`PdfViewer`), que volta na página em que a pessoa estava.
   */
  onExpand?: () => void;
  /** Põe "Editar" na barra: o app abre o mesmo PDF no `PdfEditor` e decide onde guardar. */
  onEdit?: () => void;
  className?: string;
};

/**
 * Um PDF lido dentro do app, igual em qualquer navegador e no celular (o leitor embutido do navegador não aparece em
 * muitos celulares, que só oferecem baixar). Páginas com rolagem contínua, miniaturas e sumário ao lado, busca no
 * texto, zoom por botões, lista, Ctrl + roda, pinça e toque duplo, arrastar para mover, girar, ir para uma página,
 * imprimir, e sempre "Abrir em outra aba" e "Baixar". Reabre na página em que a pessoa parou.
 *
 * Ocupa o espaço que o pai dá (`className` define a altura). A biblioteca do PDF só é baixada quando ele aparece.
 * Atalhos: Ctrl + F busca; Ctrl + P imprime; + e − aproximam e afastam; Ctrl + 0 volta ao automático; ← e → passam
 * as páginas; Home e End vão ao começo e ao fim; R gira.
 */
export function PdfDocument({
  src,
  title,
  downloadHref,
  openHref = src,
  leading,
  trailing,
  defaultThumbnails = true,
  onExpand,
  onEdit,
  className,
}: PdfDocumentProps) {
  const root = useRef<HTMLDivElement | null>(null);
  const container = useRef<HTMLDivElement | null>(null);
  const pages = useRef<HTMLDivElement | null>(null);
  const pdf = usePdfDocument(src, container, pages);
  const mobile = useIsMobile();
  const [searching, setSearching] = useState(false);
  const [panel, setPanel] = useState(defaultThumbnails);
  const [sheet, setSheet] = useState(false);
  const [printFailed, setPrintFailed] = useState(false);
  const ready = pdf.status === "ready";
  const navigable = pdf.pageCount > 1 || pdf.outline.length > 0;
  const showPanel = !mobile && panel && ready && navigable;
  const showSheet = mobile && sheet && ready;

  const { clearFind } = pdf;
  const closeSearch = useCallback(() => {
    setSearching(false);
    clearFind();
    container.current?.focus({ preventScroll: true });
  }, [clearFind]);
  const closeSheet = useCallback(() => setSheet(false), []);

  // Esc fecha primeiro o que está por cima do documento (as páginas, a busca); só depois, a janela em volta.
  useHandledEscape(showSheet, closeSheet);
  useHandledEscape(searching && !showSheet, closeSearch);

  // Aberto numa janela, o documento já recebe o teclado (setas, Page Down): o foco que a janela pôs nela mesma ou
  // num botão da barra passa para as páginas. Dentro de uma tela, com o foco em outro lugar, não rouba.
  useEffect(() => {
    const active = document.activeElement;
    const here = root.current;
    if (!ready || !here || !active || active === document.body) return;
    if (here.contains(active) || active.contains(here)) container.current?.focus({ preventScroll: true });
  }, [ready]);

  const onPrint = async () => {
    setPrintFailed(false);
    // Um documento enorme imprime melhor pelo leitor do navegador, que não precisa desenhar tudo antes.
    if (pdf.pageCount > PDF_PRINT_MAX_PAGES && openHref) {
      window.open(openHref, "_blank", "noopener,noreferrer");
      return;
    }
    if (!(await pdf.print())) setPrintFailed(true);
  };

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (!ready || event.defaultPrevented) return;
    const command = event.ctrlKey || event.metaKey;
    const key = event.key.length === 1 ? event.key.toLowerCase() : event.key;
    const typing =
      event.target instanceof HTMLElement && event.target.closest("input, textarea, select") !== null;
    if (command && (key === "f" || key === "p")) {
      event.preventDefault();
      if (key === "f") setSearching(true);
      else void onPrint();
      return;
    }
    if (typing || event.altKey) return;
    const host = container.current;
    // Com a página mais larga que a área, as setas rolam para os lados; cabendo, passam as páginas.
    const fits = host !== null && host.scrollWidth <= host.clientWidth + 1;
    const plain: Record<string, () => void> = {
      "+": () => pdf.zoomStep(1),
      "=": () => pdf.zoomStep(1),
      "-": () => pdf.zoomStep(-1),
      r: pdf.rotate,
      Home: () => pdf.goToPage(1),
      End: () => pdf.goToPage(pdf.pageCount),
      ...(fits
        ? { ArrowLeft: () => pdf.goToPage(pdf.page - 1), ArrowRight: () => pdf.goToPage(pdf.page + 1) }
        : {}),
    };
    const withCommand: Record<string, () => void> = {
      "+": plain["+"]!,
      "=": plain["="]!,
      "-": plain["-"]!,
      "0": () => pdf.setZoom("auto"),
    };
    const action = (command ? withCommand : plain)[key];
    if (action) {
      event.preventDefault();
      action();
    }
  };

  return (
    // O atalho de teclado vale para o documento inteiro; os controles continuam com o próprio teclado.
    // eslint-disable-next-line jsx-a11y/no-static-element-interactions
    <div
      ref={root}
      onKeyDown={onKeyDown}
      className={cn("flex min-h-0 flex-col bg-background text-foreground", className)}
    >
      <PdfToolbar
        pdf={pdf}
        title={title}
        mobile={mobile}
        leading={leading}
        trailing={trailing}
        openHref={openHref}
        downloadHref={downloadHref}
        panel={panel}
        onTogglePanel={() => setPanel((value) => !value)}
        searching={searching}
        onToggleSearch={() => (searching ? closeSearch() : setSearching(true))}
        onPrint={() => void onPrint()}
        onExpand={onExpand}
        onEdit={onEdit}
      />

      <div className="flex min-h-0 flex-1">
        {showPanel ? <PdfPanel pdf={pdf} className="w-44 shrink-0 border-r bg-muted/40" /> : null}

        <div className="relative min-w-0 flex-1 bg-muted/60">
          {searching && ready ? (
            <PdfSearchBar
              matches={pdf.matches}
              findState={pdf.findState}
              onFind={pdf.find}
              onClose={closeSearch}
              className="absolute top-2 right-2 left-2 z-20 sm:left-auto sm:w-[26rem]"
            />
          ) : null}

          {/* A área de rolagem precisa de posição absoluta (exigência do PDF.js). O toque rola; a pinça é do documento. */}
          {/* Rolagem com o teclado (setas, Page Down) pede que a área receba o foco. */}
          <div
            ref={container}
            // eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex
            tabIndex={0}
            role="document"
            aria-label={title}
            aria-busy={!ready}
            className={cn(
              "absolute inset-0 touch-pan-x touch-pan-y overflow-auto overscroll-contain outline-none focus-visible:ring-2 focus-visible:ring-ring/50 focus-visible:ring-inset",
              // Arrastar move o documento (fora do texto): a mão aberta avisa, a fechada acompanha.
              "data-panning:cursor-grabbing data-panning:select-none [&_.page]:cursor-grab [&[data-panning]_*]:cursor-grabbing",
              !ready && "invisible",
            )}
          >
            {/* `pdfViewer` é a classe que o CSS do PDF.js espera na lista de páginas. */}
            <div
              ref={pages}
              // eslint-disable-next-line better-tailwindcss/no-unknown-classes
              className="pdfViewer py-2 pb-[max(4.5rem,env(safe-area-inset-bottom))] md:pb-4 [&_.canvasWrapper]:overflow-hidden [&_.canvasWrapper]:rounded-sm [&_.canvasWrapper]:shadow-md"
            />
          </div>

          {pdf.status === "loading" ? <PdfLoading progress={pdf.progress} /> : null}
          {pdf.status === "password" ? (
            <PdfPasswordForm wrong={pdf.wrongPassword} onSubmit={pdf.submitPassword} />
          ) : null}
          {pdf.status === "error" && pdf.failure ? (
            <PdfError
              failure={pdf.failure}
              onRetry={pdf.retry}
              openHref={openHref}
              downloadHref={downloadHref}
            />
          ) : null}

          {pdf.printing ? (
            <PdfNotice>
              <Spinner className="size-4" aria-hidden />
              Preparando a impressão… {pdf.printing.done} de {pdf.printing.total}
            </PdfNotice>
          ) : null}
          {printFailed && !pdf.printing ? (
            <PdfNotice onDismiss={() => setPrintFailed(false)}>
              Não deu para preparar a impressão. Baixe o arquivo para imprimir.
            </PdfNotice>
          ) : null}

          {ready && mobile ? (
            <MobileControls pdf={pdf} onPages={navigable ? () => setSheet(true) : undefined} />
          ) : null}
          {showSheet ? (
            <PdfPanel pdf={pdf} onClose={closeSheet} className="absolute inset-0 z-30 bg-background" />
          ) : null}
        </div>
      </div>
    </div>
  );
}
