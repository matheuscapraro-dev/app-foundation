import { useCallback, useState, type RefCallback } from "react";

/**
 * Diz se um bloco está mais estreito que `width` (em px), acompanhando o tamanho dele. Serve para
 * decidir a ESTRUTURA pelo espaço que sobra para a tela, e não pela janela: no tablet com a barra
 * lateral aberta, a janela é larga mas a tela tem pouco espaço. Para só mudar estilo, use container
 * query no CSS.
 *
 * Antes da primeira medida (e onde não há medida, como nas provas) responde `false`: o layout largo.
 */
export function useContainerBelow<T extends HTMLElement>(width: number): [RefCallback<T>, boolean] {
  const [below, setBelow] = useState(false);

  const ref = useCallback(
    (element: T | null) => {
      if (!element || typeof ResizeObserver === "undefined") return;

      const measure = () => {
        const current = element.getBoundingClientRect().width;
        // Sem medida (elemento fora da tela ou ambiente sem layout): fica como está.
        if (current > 0) setBelow(current < width);
      };

      measure();
      const observer = new ResizeObserver(measure);
      observer.observe(element);
      return () => observer.disconnect();
    },
    [width],
  );

  return [ref, below];
}
