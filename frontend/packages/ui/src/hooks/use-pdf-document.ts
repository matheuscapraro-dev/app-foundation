import type { PDFDocumentProxy } from "pdfjs-dist";
import { useCallback, useEffect, useRef, useState, type RefObject } from "react";
import { loadPdfEngine } from "@foundation/ui/lib/pdf-engine";
import { doubleTap, dragToPan, zoomGestures } from "@foundation/ui/lib/pdf-gestures";
import { recallPdfPlace, rememberPdfPlace } from "@foundation/ui/lib/pdf-place";
import { printPdf } from "@foundation/ui/lib/pdf-print";
import {
  failureOf,
  PdfSession,
  type PdfFailure,
  type PdfFindState,
  type PdfMatches,
  type PdfOutlineItem,
  type PdfSessionEvents,
} from "@foundation/ui/lib/pdf-session";
import type { PdfFit, PdfZoom } from "@foundation/ui/lib/pdf-zoom";

export type { PdfFailure, PdfFindState, PdfMatches, PdfOutlineItem };

/** A impressão em preparo: quantas páginas já estão prontas. */
export type PdfPrinting = { done: number; total: number };

export type PdfStatus = "loading" | "password" | "ready" | "error";

export type PdfDocumentState = {
  status: PdfStatus;
  failure: PdfFailure | null;
  /** De 0 a 1 enquanto baixa; `null` quando o servidor não diz o tamanho. */
  progress: number | null;
  /** A senha digitada estava errada. */
  wrongPassword: boolean;
  document: PDFDocumentProxy | null;
  pageCount: number;
  page: number;
  scale: number;
  /** O encaixe em uso, ou `null` quando a escala foi escolhida. */
  fit: PdfFit | null;
  rotation: number;
  matches: PdfMatches;
  findState: PdfFindState | null;
  /** O sumário do PDF (vazio quando ele não tem). */
  outline: PdfOutlineItem[];
  /** A impressão em preparo, ou `null`. */
  printing: PdfPrinting | null;
};

export type PdfDocumentController = PdfDocumentState & {
  goToPage: (page: number) => void;
  setZoom: (zoom: PdfZoom) => void;
  zoomStep: (direction: 1 | -1) => void;
  rotate: () => void;
  submitPassword: (password: string) => void;
  find: (query: string, options?: { again?: boolean; previous?: boolean }) => void;
  clearFind: () => void;
  goToOutline: (item: PdfOutlineItem) => void;
  /** Prepara as páginas e abre a janela de impressão. `false` quando não deu (a tela oferece outro caminho). */
  print: () => Promise<boolean>;
  retry: () => void;
};

const INITIAL: PdfDocumentState = {
  status: "loading",
  failure: null,
  progress: null,
  wrongPassword: false,
  document: null,
  pageCount: 0,
  page: 1,
  scale: 1,
  fit: "auto",
  rotation: 0,
  matches: { current: 0, total: 0 },
  findState: null,
  outline: [],
  printing: null,
};

const NO_MATCHES: Pick<PdfDocumentState, "matches" | "findState"> = {
  matches: { current: 0, total: 0 },
  findState: null,
};

/**
 * Abre o PDF de `src` no leitor do PDF.js dentro de `container` (a área de rolagem, em posição absoluta) e
 * `pages` (a lista de páginas): só as páginas perto da vista são desenhadas, o texto pode ser selecionado e buscado,
 * e os links do PDF abrem em outra aba. Devolve o estado (página, zoom, busca) e os comandos da barra.
 */
export function usePdfDocument(
  src: string,
  container: RefObject<HTMLDivElement | null>,
  pages: RefObject<HTMLDivElement | null>,
): PdfDocumentController {
  const [state, setState] = useState<PdfDocumentState>(INITIAL);
  const [attempt, setAttempt] = useState(0);
  const [opened, setOpened] = useState(src);
  const session = useRef<PdfSession | null>(null);
  const update = useCallback(
    (patch: Partial<PdfDocumentState>) => setState((old) => ({ ...old, ...patch })),
    [],
  );

  // Outro arquivo no mesmo leitor: volta ao começo (no render, e não num efeito, para não piscar o anterior).
  if (opened !== src) {
    setOpened(src);
    setState(INITIAL);
  }

  useEffect(() => {
    const host = container.current;
    const list = pages.current;
    if (!host || !list) return;
    let cancelled = false;
    let current: PdfSession | null = null;

    void (async () => {
      try {
        const engine = await loadPdfEngine();
        if (cancelled) return;
        const start = recallPdfPlace(src);
        const place = start ?? { page: 1, rotation: 0 };
        const events: PdfSessionEvents = {
          onProgress: (progress) => update({ progress }),
          onPassword: (wrong) => update({ status: "password", wrongPassword: wrong }),
          onPage: (page) => {
            place.page = page;
            rememberPdfPlace(src, place);
            update({ page });
          },
          onScale: (scale, fit) => update({ scale, fit }),
          onRotation: (rotation) => {
            place.rotation = rotation;
            rememberPdfPlace(src, place);
            update({ rotation });
          },
          onMatches: (matches) => update({ matches }),
          onFindState: (findState) => update({ findState }),
        };
        current = new PdfSession(engine, host, list, src, events, start);
        session.current = current;
        const document = await current.document;
        if (cancelled) return;
        update({ status: "ready", document, pageCount: document.numPages, wrongPassword: false });
        const outline = await current.outline().catch(() => []);
        if (!cancelled) update({ outline });
      } catch (error) {
        if (!cancelled) update({ status: "error", failure: failureOf(error) });
      }
    })();

    return () => {
      cancelled = true;
      session.current = null;
      current?.destroy();
    };
  }, [src, attempt, container, pages, update]);

  const ready = state.status === "ready";

  useEffect(() => {
    const host = container.current;
    if (!host || !ready) return;
    const observer = new ResizeObserver(() => session.current?.refit());
    observer.observe(host);
    return () => observer.disconnect();
  }, [container, ready]);

  useEffect(() => {
    const host = container.current;
    if (!host || !ready) return;
    const target = () => session.current;
    const stops = [zoomGestures(host, target), dragToPan(host), doubleTap(host, target)];
    return () => stops.forEach((stop) => stop());
  }, [container, ready]);

  const goToPage = useCallback((page: number) => session.current?.goToPage(page), []);
  const setZoom = useCallback((zoom: PdfZoom) => session.current?.setZoom(zoom), []);
  const zoomStep = useCallback((direction: 1 | -1) => session.current?.zoomStep(direction), []);
  const rotate = useCallback(() => session.current?.rotate(), []);

  const submitPassword = useCallback(
    (password: string) => {
      if (session.current?.submitPassword(password)) update({ status: "loading" });
    },
    [update],
  );

  const find = useCallback(
    (query: string, options?: { again?: boolean; previous?: boolean }) => {
      if (query.trim() === "") update(NO_MATCHES);
      session.current?.find(query, options);
    },
    [update],
  );

  const clearFind = useCallback(() => {
    session.current?.clearFind();
    update(NO_MATCHES);
  }, [update]);

  const goToOutline = useCallback((item: PdfOutlineItem) => session.current?.goToOutline(item), []);

  const { document, rotation } = state;
  const printJob = useRef<AbortController | null>(null);
  const print = useCallback(async () => {
    if (!document || printJob.current) return false;
    const job = new AbortController();
    printJob.current = job;
    update({ printing: { done: 0, total: document.numPages } });
    try {
      await printPdf(document, {
        rotation,
        signal: job.signal,
        onProgress: (done, total) => update({ printing: { done, total } }),
      });
      return true;
    } catch {
      // Cancelada por quem fechou o documento não é falha.
      return job.signal.aborted;
    } finally {
      printJob.current = null;
      if (!job.signal.aborted) update({ printing: null });
    }
  }, [document, rotation, update]);

  // Fechou o documento (ou trocou de arquivo) no meio do preparo: a impressão para.
  useEffect(() => () => printJob.current?.abort(), [src]);

  const retry = useCallback(() => {
    setState(INITIAL);
    setAttempt((value) => value + 1);
  }, []);

  return {
    ...state,
    goToPage,
    setZoom,
    zoomStep,
    rotate,
    submitPassword,
    find,
    clearFind,
    goToOutline,
    print,
    retry,
  };
}
