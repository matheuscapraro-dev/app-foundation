import { useEffect, useState } from "react";

export type ColumnWidthOptions = {
  /** Onde a largura escolhida fica guardada neste navegador (chave do localStorage). */
  storageKey: string;
  /** A largura de fábrica, em px: a de antes de a pessoa arrastar e a da volta (duplo clique). */
  defaultWidth: number;
  min: number;
  max: number;
};

export type ColumnWidth = {
  width: number;
  min: number;
  max: number;
  defaultWidth: number;
  setWidth: (width: number) => void;
};

/**
 * A largura de uma coluna que a pessoa ajusta arrastando (ver `ColumnResizeHandle`), lembrada neste
 * navegador. Sem armazenamento (janela anônima, bloqueado) vale só enquanto a tela está aberta.
 */
export function useColumnWidth({ storageKey, defaultWidth, min, max }: ColumnWidthOptions): ColumnWidth {
  const clamp = (value: number) => Math.round(Math.min(max, Math.max(min, value)));
  const [width, setRaw] = useState(() => clamp(read(storageKey) ?? defaultWidth));

  useEffect(() => {
    try {
      if (width === defaultWidth) window.localStorage.removeItem(storageKey);
      else window.localStorage.setItem(storageKey, String(width));
    } catch {
      // Sem armazenamento: a largura vale só nesta tela.
    }
  }, [storageKey, width, defaultWidth]);

  return { width, min, max, defaultWidth, setWidth: (next) => setRaw(clamp(next)) };
}

function read(key: string): number | undefined {
  try {
    const value = Number(window.localStorage.getItem(key));
    return Number.isFinite(value) && value > 0 ? value : undefined;
  } catch {
    return undefined;
  }
}
