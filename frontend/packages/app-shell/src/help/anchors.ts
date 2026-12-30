// Os elementos que os passeios apontam: marcados na tela com `data-help="<nome>"`.
import type { TourStep } from "@foundation/app-shell/help/model";

/** O elemento de um passo, se está na tela agora (marcado com `data-help` e visível). */
export function findAnchor(anchor: string): Element | null {
  const element = document.querySelector(`[data-help="${CSS.escape(anchor)}"]`);
  return element && element.getClientRects().length > 0 ? element : null;
}

/** Os passos cujo elemento está na tela: no celular ou sem permissão, alguns ficam de fora. */
export function availableSteps(steps: readonly TourStep[]): TourStep[] {
  return steps.filter((step) => findAnchor(step.anchor));
}
