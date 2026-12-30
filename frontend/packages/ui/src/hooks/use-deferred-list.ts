import { useDeferredValue } from "react";

/**
 * Uma lista que passa por uma transição do React quando muda (para os `<ViewTransition>` dos itens
 * animarem quem entra, sai ou muda de lugar), mas aparece na hora quando chega pela primeira vez:
 * a primeira pintura não precisa de animação, e um render com a lista ainda vazia deixaria a tela
 * (e as provas) vendo um quadro sem itens. Memoize `items`; uma lista nova a cada render nunca
 * terminaria a transição.
 */
export function useDeferredList<T>(items: readonly T[]): readonly T[] {
  const deferred = useDeferredValue(items);
  return deferred.length === 0 && items.length > 0 ? items : deferred;
}
