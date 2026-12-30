// A ajuda do app: se o painel está aberto e em qual artigo, e o passeio em andamento. Mora fora dos
// componentes, para qualquer tela abrir a ajuda num artigo sem passar nada por props, e para o painel
// continuar aberto enquanto a pessoa navega (o "Ir para…" de um artigo).
import { createSmallStore } from "@foundation/app-shell/lib/store";
import type { HelpKind, TourStep } from "@foundation/app-shell/help/model";

export type HelpArticleId = `${HelpKind}/${string}`;

type HelpState = { open: boolean; articleId: string | null; tour: TourStep[] | null };

export const helpState = createSmallStore<HelpState>({ open: false, articleId: null, tour: null });

/** Abre a ajuda (no início, ou direto num artigo). */
export function openHelp(articleId: HelpArticleId | null = null): void {
  helpState.set((current) => ({ ...current, open: true, articleId }));
}

export function setHelpOpen(open: boolean): void {
  helpState.set((current) => (current.open === open ? current : { ...current, open }));
}

export function toggleHelp(): void {
  helpState.set((current) => ({ ...current, open: !current.open }));
}

export function setHelpArticle(articleId: string | null): void {
  helpState.set((current) => ({ ...current, articleId }));
}

export function startTour(tour: TourStep[]): void {
  helpState.set((current) => ({ ...current, open: false, tour }));
}

export function endTour(): void {
  helpState.set((current) => ({ ...current, tour: null }));
}

/**
 * O id de um artigo citado no código ("Saiba mais" de uma lista vazia). Só devolve o id: existe para a
 * prova da ajuda do app achar o que o código cita e conferir que existe.
 */
export const helpArticle = (id: HelpArticleId): HelpArticleId => id;

/** Se a tecla veio de quem está escrevendo (campo, editor): aí o "?" é texto, não atalho. */
export function isTyping(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) {
    return false;
  }
  return target.isContentEditable || ["INPUT", "TEXTAREA", "SELECT"].includes(target.tagName);
}
