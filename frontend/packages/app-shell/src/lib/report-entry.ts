// A porta de entrada do Reportar para o resto da casca. O botão Reportar só existe na área logada e só
// quando o app o liga; o menu da conta e a paleta de comandos estão em todo app. Este registro fica no
// meio: o botão se inscreve quando está disponível, e o menu e a paleta oferecem "Reportar" só se houver
// alguém inscrito. Assim eles não carregam o código do botão, e um app sem o Reportar não mostra nada.
import { createSmallStore, useStoreValue } from "@foundation/app-shell/lib/store";

/** Os tipos de relato, como o servidor os chama. */
export type ReportEntryKind = "Problem" | "Suggestion" | "Question";

type ReportEntry = (kind?: ReportEntryKind) => void;

const entry = createSmallStore<{ open: ReportEntry | null }>({ open: null });

/** O botão Reportar se inscreve ao ficar disponível e sai (`null`) ao deixar de estar. */
export function setReportEntry(open: ReportEntry | null): void {
  entry.set((current) => (current.open === open ? current : { open }));
}

/** Como abrir o Reportar daqui, ou `null` quando o app não o tem (ou o servidor não aceita). */
export function useReportEntry(): ReportEntry | null {
  return useStoreValue(entry, (state) => state.open);
}

const OVERLAY_SELECTOR = '[role="dialog"], [role="menu"], [role="listbox"], [data-ending-style]';
const MAX_WAIT_MS = 800;
const nextFrame = () => new Promise<void>((resolve) => requestAnimationFrame(() => resolve()));

/**
 * Espera o menu ou a paleta que abriu o Reportar sair da tela (com a animação de saída) antes de chamar
 * `open`: o print é tirado ao abrir, e com o menu ainda por cima ele mostraria o menu, não a tela.
 * Desiste em 0,8 s, para nunca deixar a pessoa esperando.
 */
export function openAfterOverlaysClose(open: () => void): void {
  void (async () => {
    const started = performance.now();
    await nextFrame();
    while (document.querySelector(OVERLAY_SELECTOR) && performance.now() - started < MAX_WAIT_MS) {
      await new Promise((resolve) => window.setTimeout(resolve, 40));
    }
    await nextFrame();
    open();
  })();
}
