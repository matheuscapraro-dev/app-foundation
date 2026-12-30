import { useEffect } from "react";
import { markHandledEscape } from "@foundation/ui/lib/handled-escape";

/**
 * Enquanto `active`, o Esc faz `onEscape` e fica marcado como usado, para a janela em volta não fechar junto (a busca
 * do leitor de PDF, o painel de páginas). Na captura, antes de a janela receber a tecla.
 */
export function useHandledEscape(active: boolean, onEscape: () => void): void {
  useEffect(() => {
    if (!active) return;
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== "Escape") return;
      markHandledEscape(event);
      onEscape();
    };
    window.addEventListener("keydown", onKey, { capture: true });
    return () => window.removeEventListener("keydown", onKey, { capture: true });
  }, [active, onEscape]);
}
