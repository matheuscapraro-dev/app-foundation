import { useCallback, type RefCallback } from "react";

/** O respiro entre o pé da coluna e o fim da tela, quando ela é mais alta que a tela. */
const BOTTOM_GAP = 16;

/**
 * Uma coluna `sticky` que nunca precisa de rolagem própria. Se cabe na tela, gruda no `top` que o
 * CSS dá; se é mais alta, desce junto com a página até o fim aparecer e então gruda pelo pé. Assim
 * a página tem uma rolagem só, e a coluna inteira sempre dá para ler.
 *
 * Quem usa põe `position: sticky` e o `top` normal no CSS; o hook só troca o `top` quando falta
 * altura. Acompanha o tamanho da coluna (ResizeObserver) e o da janela.
 */
export function useStickyFit<T extends HTMLElement>(): RefCallback<T> {
  return useCallback((element: T | null) => {
    if (!element) return;

    const fit = () => {
      // Volta ao `top` do CSS para ler quanto ele vale agora (muda com a altura do cabeçalho).
      element.style.top = "";
      const top = parseFloat(getComputedStyle(element).top);
      if (Number.isNaN(top)) return;
      // Dentro de uma área que rola sozinha (uma janela grande), a altura que vale é a dela.
      const viewport = element.closest<HTMLElement>("[data-scroll-root]")?.clientHeight ?? window.innerHeight;
      const room = viewport - element.offsetHeight - BOTTOM_GAP;
      if (room < top) {
        element.style.top = `${room}px`;
      }
    };

    fit();
    const observer = new ResizeObserver(fit);
    observer.observe(element);
    window.addEventListener("resize", fit);
    return () => {
      observer.disconnect();
      window.removeEventListener("resize", fit);
      element.style.top = "";
    };
  }, []);
}
