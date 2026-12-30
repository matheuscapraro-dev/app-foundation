// Que transição entre telas cada navegação ganha. O desenho fica no CSS (globals.css, "Transição
// entre telas"); aqui só se decide o tipo, que o CSS lê por `:active-view-transition-type()`.
import type { createRouter } from "@tanstack/react-router";

type ViewTransitionOptions = Extract<
  NonNullable<Parameters<typeof createRouter>[0]["defaultViewTransition"]>,
  object
>;
type LocationChange = Parameters<Extract<ViewTransitionOptions["types"], (...args: never) => unknown>>[0];

/**
 * No monitor a tela nova sobe (`forward`) ou desce (`back`). No celular, entre os destinos da barra
 * de baixo, ela vem do lado para onde o polegar foi (`slide-left` indo para a direita na barra,
 * `slide-right` voltando), que é o que um app de celular faz; fora da barra, vale o mesmo que no monitor.
 */
export type ViewTransitionType = "forward" | "back" | "slide-left" | "slide-right";

/** O mesmo corte do `useIsMobile` (abaixo do `md:` do Tailwind). */
const MOBILE_QUERY = "(max-width: 767px)";

const isMobile = () => typeof window !== "undefined" && window.matchMedia(MOBILE_QUERY).matches;

/**
 * A ordem dos destinos da barra de baixo. Repetida de `features/navigation/model` de propósito: o
 * roteador vai para toda tela, inclusive o login, e o modelo da navegação traz os ícones junto. A
 * prova confere que as duas listas são a mesma.
 */
export const MOBILE_TAB_ORDER = ["/"] as const;

/** A posição de uma tela na barra de baixo, ou -1 se ela não está lá. */
const tabIndex = (pathname: string) =>
  MOBILE_TAB_ORDER.findIndex((to) => (to === "/" ? pathname === "/" : pathname.startsWith(to)));

/**
 * Só a troca de tela anima. Mudar a busca ou o hash na mesma tela (um filtro, uma aba, um diálogo
 * aberto pelo endereço) não é ir a outro lugar, e animar isso cansaria. Voltar no histórico é
 * `back`: a tela nova vem do outro lado.
 */
export function viewTransitionTypes(
  { fromLocation, toLocation, pathChanged }: LocationChange,
  mobile: boolean = isMobile(),
): [ViewTransitionType] | false {
  if (!pathChanged) {
    return false;
  }
  if (mobile && fromLocation) {
    const from = tabIndex(fromLocation.pathname);
    const to = tabIndex(toLocation.pathname);
    if (from >= 0 && to >= 0 && from !== to) {
      return [to > from ? "slide-left" : "slide-right"];
    }
  }
  const from = fromLocation?.state.__TSR_index ?? 0;
  const to = toLocation.state.__TSR_index ?? 0;
  return [to < from ? "back" : "forward"];
}

export const defaultViewTransition: ViewTransitionOptions = {
  types: (change) => viewTransitionTypes(change),
};
