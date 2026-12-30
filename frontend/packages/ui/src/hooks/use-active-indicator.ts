import { useLayoutEffect, useState, type RefObject } from "react";

export type IndicatorRect = { left: number; width: number };

/**
 * Onde está o item ativo (`[data-active]`) dentro de um grupo (abas, controle segmentado), para um
 * marcador deslizar até ele em vez de piscar de um para o outro. Mede de novo quando a escolha
 * muda e quando o grupo muda de tamanho (fonte carregou, janela ou painel mudou). É `null` até a
 * primeira medida: o marcador nasce já no lugar, em vez de vir deslizando do zero.
 */
export function useActiveIndicator(
  container: RefObject<HTMLElement | null>,
  active: string,
): IndicatorRect | null {
  const [rect, setRect] = useState<IndicatorRect | null>(null);

  useLayoutEffect(() => {
    const element = container.current;
    if (!element) return;

    const measure = () => {
      const item = element.querySelector<HTMLElement>("[data-active]");
      const next = item ? { left: item.offsetLeft, width: item.offsetWidth } : null;
      setRect((current) => (current?.left === next?.left && current?.width === next?.width ? current : next));
    };

    measure();
    if (typeof ResizeObserver === "undefined") return;
    const observer = new ResizeObserver(measure);
    observer.observe(element);
    return () => observer.disconnect();
  }, [container, active]);

  return rect;
}
