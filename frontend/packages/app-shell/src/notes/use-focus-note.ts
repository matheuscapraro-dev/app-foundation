import { useEffect, useRef, useState } from "react";
import { notifyInfo } from "@foundation/app-shell/lib/notify";

/** Quanto tempo a nota fica realçada depois que a página chega nela. */
const HIGHLIGHT_MS = 4_000;

/** O id do elemento de uma nota na página, para rolar até ela. */
export const noteElementId = (noteId: string) => `note-${noteId}`;

/**
 * Leva a página até uma nota (vindo de um aviso, com `?note=<id>`): rola até ela, põe o foco nela (o
 * leitor de tela lê a nota) e a realça por alguns segundos. Se a nota não existe mais, avisa em vez de
 * deixar a pessoa procurando. `notes` nulo: a lista ainda está carregando.
 */
export function useFocusNote(
  noteId: string | undefined,
  notes: readonly { id: string }[] | undefined,
): string | null {
  const [highlighted, setHighlighted] = useState<string | null>(null);
  const handled = useRef<string | undefined>(undefined);

  useEffect(() => {
    if (!noteId || handled.current === noteId || !notes) return;
    handled.current = noteId;

    if (!notes.some((note) => note.id === noteId)) {
      notifyInfo("Essa nota não existe mais.", { description: "Quem escreveu pode ter apagado." });
      return;
    }

    // Depois de a nota estar desenhada: o realce e a rolagem acontecem juntos.
    const settle = (attempt: number) => {
      const element = document.getElementById(noteElementId(noteId));
      if (!element && attempt < 30) {
        requestAnimationFrame(() => settle(attempt + 1));
        return;
      }
      setHighlighted(noteId);
      const calm = window.matchMedia?.("(prefers-reduced-motion: reduce)").matches;
      element?.scrollIntoView?.({ block: "center", behavior: calm ? "auto" : "smooth" });
      element?.focus({ preventScroll: true });
    };
    requestAnimationFrame(() => settle(0));
  }, [noteId, notes]);

  useEffect(() => {
    if (!highlighted) return;
    const timer = setTimeout(() => setHighlighted(null), HIGHLIGHT_MS);
    return () => clearTimeout(timer);
  }, [highlighted]);

  return highlighted;
}
