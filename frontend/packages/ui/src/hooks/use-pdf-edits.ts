import { useCallback, useState } from "react";
import type { PdfEdit } from "@foundation/ui/lib/pdf-edit";

type History = { past: PdfEdit[][]; now: PdfEdit[]; future: PdfEdit[][]; tag: string | null };

const LIMIT = 100;

export type PdfEditsController = {
  edits: PdfEdit[];
  /**
   * Troca a lista. `tag` junta mudanças seguidas do mesmo gesto (arrastar, digitar no mesmo campo) num passo só do
   * desfazer.
   */
  change: (next: (edits: PdfEdit[]) => PdfEdit[], tag?: string) => void;
  /** Fecha o gesto: a próxima mudança com a mesma `tag` é outro passo. */
  settle: () => void;
  undo: () => void;
  redo: () => void;
  canUndo: boolean;
  canRedo: boolean;
};

/** As edições do PDF com desfazer e refazer. */
export function usePdfEdits(initial: readonly PdfEdit[] = []): PdfEditsController {
  const [history, setHistory] = useState<History>(() => ({
    past: [],
    now: [...initial],
    future: [],
    tag: null,
  }));

  const change = useCallback((next: (edits: PdfEdit[]) => PdfEdit[], tag?: string) => {
    setHistory((old) => {
      const now = next(old.now);
      if (now === old.now) return old;
      const same = tag !== undefined && tag === old.tag;
      return {
        past: same ? old.past : [...old.past, old.now].slice(-LIMIT),
        now,
        future: [],
        tag: tag ?? null,
      };
    });
  }, []);
  const settle = useCallback(() => setHistory((old) => (old.tag === null ? old : { ...old, tag: null })), []);
  const undo = useCallback(
    () =>
      setHistory((old) => {
        const now = old.past.at(-1);
        return now ? { past: old.past.slice(0, -1), now, future: [old.now, ...old.future], tag: null } : old;
      }),
    [],
  );
  const redo = useCallback(
    () =>
      setHistory((old) => {
        const now = old.future[0];
        return now ? { past: [...old.past, old.now], now, future: old.future.slice(1), tag: null } : old;
      }),
    [],
  );

  return {
    edits: history.now,
    change,
    settle,
    undo,
    redo,
    canUndo: history.past.length > 0,
    canRedo: history.future.length > 0,
  };
}
