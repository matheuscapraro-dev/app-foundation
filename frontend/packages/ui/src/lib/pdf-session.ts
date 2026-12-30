// Um PDF aberto no leitor do PDF.js: monta o leitor (páginas, links, busca), repassa o que acontece nele (página,
// zoom, busca) e recebe os comandos da barra. Sem React: a tela só liga os eventos ao estado.
import type { PDFDocumentLoadingTask, PDFDocumentProxy } from "pdfjs-dist";
import type { EventBus, PDFViewer } from "pdfjs-dist/web/pdf_viewer.mjs";
import { documentParams, type PdfEngine } from "@foundation/ui/lib/pdf-engine";
import type { PdfPlace } from "@foundation/ui/lib/pdf-place";
import {
  clampScale,
  isPdfFit,
  nextRotation,
  PDF_MAX_SCALE,
  PDF_MIN_SCALE,
  stepScale,
  type PdfFit,
  type PdfZoom,
} from "@foundation/ui/lib/pdf-zoom";

export type PdfMatches = { current: number; total: number };

/** Um item do sumário do PDF: leva a um ponto do documento (`dest`) ou a um endereço de fora (`url`). */
export type PdfOutlineItem = {
  title: string;
  dest: string | unknown[] | null;
  url: string | null;
  items: PdfOutlineItem[];
};

/** Quanto o toque duplo aproxima a partir do encaixe. */
const DOUBLE_TAP_ZOOM = 2.5;

/** O estado da busca, como o PDF.js conta: achou, não achou, deu a volta no documento, ainda procurando. */
export type PdfFindState = "found" | "not-found" | "wrapped" | "pending";

const FIND_STATES: PdfFindState[] = ["found", "not-found", "wrapped", "pending"];

/** Por que o PDF não abriu, para a mensagem certa. */
export type PdfFailure = "invalid" | "missing" | "network";

export type PdfSessionEvents = {
  onProgress: (progress: number | null) => void;
  onPassword: (wrong: boolean) => void;
  onPage: (page: number) => void;
  onScale: (scale: number, fit: PdfFit | null) => void;
  onRotation: (rotation: number) => void;
  onMatches: (matches: PdfMatches) => void;
  onFindState: (state: PdfFindState | null) => void;
};

export function failureOf(error: unknown): PdfFailure {
  const name = error instanceof Error ? error.name : "";
  if (name === "InvalidPDFException") return "invalid";
  if (name === "ResponseException" || name === "MissingPDFException") {
    const status = (error as { status?: number }).status ?? 0;
    return status >= 400 && status < 500 ? "missing" : "network";
  }
  return "network";
}

export class PdfSession {
  readonly #viewer: PDFViewer;
  readonly #eventBus: EventBus;
  readonly #task: PDFDocumentLoadingTask;
  readonly #release: () => void;
  readonly #goTo: (dest: string | unknown[]) => void;
  #fit: PdfFit = "auto";
  #respond: ((password: string) => void) | null = null;

  constructor(
    { pdfjs, viewer: lib }: PdfEngine,
    container: HTMLDivElement,
    pages: HTMLDivElement,
    src: string,
    events: PdfSessionEvents,
    /** Onde a pessoa parou da outra vez: o documento abre ali. */
    start: PdfPlace | null = null,
  ) {
    const eventBus = new lib.EventBus();
    const linkService = new lib.PDFLinkService({
      eventBus,
      externalLinkTarget: lib.LinkTarget.BLANK,
      externalLinkRel: "noopener noreferrer nofollow",
    });
    const findController = new lib.PDFFindController({ eventBus, linkService });
    const viewer = new lib.PDFViewer({
      container,
      viewer: pages,
      eventBus,
      linkService,
      findController,
      // A borda transparente do PDF.js dá o respiro em volta da página (e o encaixe já desconta); a sombra é nossa.
      removePageBorders: false,
      // Formulários do PDF aparecem, mas não se preenchem: é um leitor.
      annotationMode: pdfjs.AnnotationMode.ENABLE,
    });
    linkService.setViewer(viewer);

    eventBus.on("pagesinit", () => {
      viewer.currentScaleValue = "auto";
      if (!start) return;
      if (start.rotation !== 0) viewer.pagesRotation = start.rotation;
      if (start.page > 1 && start.page <= viewer.pagesCount) viewer.currentPageNumber = start.page;
    });
    eventBus.on("pagechanging", ({ pageNumber }: { pageNumber: number }) => events.onPage(pageNumber));
    eventBus.on("scalechanging", ({ scale, presetValue }: { scale: number; presetValue?: string }) =>
      events.onScale(scale, presetValue && isPdfFit(presetValue) ? presetValue : null),
    );
    eventBus.on("rotationchanging", ({ pagesRotation }: { pagesRotation: number }) =>
      events.onRotation(pagesRotation),
    );
    eventBus.on("updatefindmatchescount", ({ matchesCount }: { matchesCount: PdfMatches }) =>
      events.onMatches(matchesCount),
    );
    eventBus.on(
      "updatefindcontrolstate",
      ({ state, matchesCount }: { state: number; matchesCount?: PdfMatches }) => {
        events.onFindState(FIND_STATES[state] ?? null);
        if (matchesCount) events.onMatches(matchesCount);
      },
    );

    const task = pdfjs.getDocument(documentParams(src, pdfjs.version));
    task.onProgress = ({ loaded, total }: { loaded: number; total: number }) =>
      events.onProgress(total > 0 ? Math.min(loaded / total, 1) : null);
    task.onPassword = (respond: (password: string) => void, reason: number) => {
      this.#respond = respond;
      events.onPassword(reason === pdfjs.PasswordResponses.INCORRECT_PASSWORD);
    };

    this.#viewer = viewer;
    this.#eventBus = eventBus;
    this.#task = task;
    this.#goTo = (dest) => void linkService.goToDestination(dest as string | unknown[]);
    this.#release = () => {
      viewer.setDocument(null);
      linkService.setDocument(null);
    };
    void task.promise.then(
      (document) => {
        viewer.setDocument(document);
        linkService.setDocument(document, null);
      },
      () => undefined,
    );
  }

  /** O documento, quando terminar de abrir (falha se o arquivo não abrir). */
  get document(): Promise<PDFDocumentProxy> {
    return this.#task.promise;
  }

  submitPassword(password: string): boolean {
    const respond = this.#respond;
    this.#respond = null;
    respond?.(password);
    return respond !== null;
  }

  goToPage(page: number): void {
    if (page >= 1 && page <= this.#viewer.pagesCount) this.#viewer.currentPageNumber = page;
  }

  setZoom(zoom: PdfZoom): void {
    if (typeof zoom === "number") {
      this.#viewer.currentScale = clampScale(zoom);
      return;
    }
    this.#fit = zoom;
    this.#viewer.currentScaleValue = zoom;
  }

  zoomStep(direction: 1 | -1): void {
    this.#viewer.currentScale = stepScale(this.#viewer.currentScale, direction);
  }

  /** Zoom em volta de um ponto da tela (gesto de pinça ou Ctrl + roda). */
  zoomAt(factor: number, x: number, y: number): void {
    const target = this.#viewer.currentScale * factor;
    if ((target <= PDF_MIN_SCALE && factor < 1) || (target >= PDF_MAX_SCALE && factor > 1)) return;
    this.#viewer.updateScale({ scaleFactor: factor, origin: [x, y], drawingDelay: 300 });
  }

  /** O toque duplo: do encaixe, aproxima em volta do ponto; já aproximado, volta ao encaixe. */
  toggleZoomAt(x: number, y: number): void {
    if (!isPdfFit(this.#viewer.currentScaleValue)) {
      this.#viewer.currentScaleValue = this.#fit;
      return;
    }
    const factor = Math.min(DOUBLE_TAP_ZOOM, PDF_MAX_SCALE / this.#viewer.currentScale);
    this.#viewer.updateScale({ scaleFactor: factor, origin: [x, y] });
  }

  /** O sumário do documento (vazio quando o PDF não tem). */
  async outline(): Promise<PdfOutlineItem[]> {
    type Raw = { title: string; dest: string | unknown[] | null; url: string | null; items: Raw[] };
    const map = (items: Raw[]): PdfOutlineItem[] =>
      items.map((item) => ({
        title: item.title.trim(),
        dest: item.dest,
        url: item.url,
        items: map(item.items),
      }));
    const raw = (await (await this.#task.promise).getOutline()) as Raw[] | null;
    return map(raw ?? []);
  }

  goToOutline(item: PdfOutlineItem): void {
    if (item.dest) this.#goTo(item.dest);
    else if (item.url) window.open(item.url, "_blank", "noopener,noreferrer");
  }

  /** O encaixe (largura, página inteira) vale para o tamanho da área: recalcula quando ela muda. */
  refit(): void {
    const fit = this.#viewer.currentScaleValue;
    if (isPdfFit(fit)) this.#viewer.currentScaleValue = fit;
  }

  rotate(): void {
    this.#viewer.pagesRotation = nextRotation(this.#viewer.pagesRotation);
  }

  find(
    query: string,
    { again = false, previous = false }: { again?: boolean; previous?: boolean } = {},
  ): void {
    if (query.trim() === "") return this.clearFind();
    this.#eventBus.dispatch("find", {
      source: null,
      type: again ? "again" : "",
      query,
      caseSensitive: false,
      entireWord: false,
      highlightAll: true,
      findPrevious: previous,
      matchDiacritics: false,
    });
  }

  clearFind(): void {
    this.#eventBus.dispatch("findbarclose", { source: null });
  }

  destroy(): void {
    this.#respond = null;
    this.#release();
    void this.#task.destroy();
  }
}
