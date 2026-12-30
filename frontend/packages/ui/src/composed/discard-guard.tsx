import { useCallback, useEffect, useRef, useState, type FormEvent, type ReactNode } from "react";
import { Button } from "@foundation/ui/components/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@foundation/ui/components/dialog";

// Uma janela com formulário fecha por acidente (clique fora, Esc, arrastar a folha no celular) e leva
// junto o que a pessoa digitou. Aqui a janela percebe sozinha que um campo de formulário mudou e, nesses
// fechamentos, pergunta antes. Fechar de propósito (o X, "Cancelar", ou o app depois de salvar) não
// pergunta nada.

/** Os fechamentos que acontecem sem querer; os outros são um botão que a pessoa apertou. */
const ACCIDENTAL_REASONS = new Set(["outside-press", "escape-key", "swipe", "close-watcher"]);

/** Onde uma digitação conta como trabalho: o formulário, ou o bloco que a tela marcou. */
const EDITABLE_AREA = "form, [data-unsaved-fields]";

type CloseDetails = { reason?: string } | undefined;

type DiscardGuard = {
  /** Entra no lugar do `onOpenChange` da janela. */
  onOpenChange: (open: boolean, details?: CloseDetails) => void;
  /** Troca o conteúdo da janela sem fechá-la (o próximo registro); pergunta antes se há campo preenchido. */
  leave: (go: () => void) => void;
  /** Envolve o conteúdo da janela: é por ele que a digitação é percebida, e a pergunta mora dentro. */
  wrap: (children: ReactNode) => ReactNode;
};

/** O campo ainda está na tela e com texto. Nota já enviada (o campo esvaziou) ou edição já fechada não conta. */
function stillHolds(field: Element): boolean {
  if (!field.isConnected) return false;
  const text = "value" in field ? String(field.value) : (field.textContent ?? "");
  return text.trim() !== "";
}

/**
 * Guarda o que foi digitado numa janela. Só conta campo dentro de um `<form>` (ou de um bloco marcado
 * com `data-unsaved-fields`, para a tela que edita sem `<form>`): a busca de uma lista ou de um seletor
 * não é trabalho que se perde. Tela que muda por botão (mover, incluir, tirar) diz por `unsaved` que há
 * mudança sem salvar.
 */
export function useDiscardGuard(
  open: boolean,
  onOpenChange: (open: boolean) => void,
  enabled = true,
  unsaved = false,
): DiscardGuard {
  const edited = useRef(false);
  const fields = useRef(new Set<Element>());
  const [asking, setAsking] = useState(false);
  // Para onde a pessoa ia quando a pergunta abriu; sem destino, a janela ia fechar.
  const [destination, setDestination] = useState<{ go: () => void }>();

  // Fechou (por qualquer caminho, inclusive o app depois de salvar): a próxima abertura começa limpa.
  if (!open && asking) {
    setAsking(false);
  }
  useEffect(() => {
    if (!open) {
      edited.current = false;
      fields.current.clear();
    }
  }, [open]);

  const guarded = useCallback(
    (next: boolean, details?: CloseDetails) => {
      if (!next && enabled && (edited.current || unsaved) && ACCIDENTAL_REASONS.has(details?.reason ?? "")) {
        setDestination(undefined);
        setAsking(true);
        return;
      }
      onOpenChange(next);
    },
    [enabled, unsaved, onOpenChange],
  );

  const goTo = useCallback((go: () => void) => {
    edited.current = false;
    fields.current.clear();
    go();
  }, []);

  const leave = useCallback(
    (go: () => void) => {
      if (enabled && (unsaved || [...fields.current].some(stillHolds))) {
        setDestination({ go });
        setAsking(true);
        return;
      }
      goTo(go);
    },
    [enabled, unsaved, goTo],
  );

  const markEdited = useCallback((event: FormEvent<HTMLElement>) => {
    // O evento do React atravessa portais; o `closest` olha o DOM, então a busca de um seletor aberto
    // por cima (que mora fora do formulário) não conta.
    if (event.target instanceof Element && event.target.closest(EDITABLE_AREA)) {
      edited.current = true;
      fields.current.add(event.target);
    }
  }, []);

  const wrap = useCallback(
    (children: ReactNode) => (
      <div data-slot="discard-guard" className="contents" onInput={markEdited}>
        {children}
        <Dialog open={asking} onOpenChange={setAsking}>
          <DialogContent showCloseButton={false} className="sm:max-w-sm">
            <DialogHeader>
              <DialogTitle>Descartar o que você digitou?</DialogTitle>
              <DialogDescription>
                {destination
                  ? "Você vai para outro registro e o que preencheu não é salvo."
                  : "A janela fecha e o que você preencheu não é salvo."}
              </DialogDescription>
            </DialogHeader>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setAsking(false)}>
                Continuar editando
              </Button>
              <Button
                type="button"
                variant="destructive"
                onClick={() => {
                  setAsking(false);
                  if (destination) goTo(destination.go);
                  else onOpenChange(false);
                }}
              >
                Descartar
              </Button>
            </DialogFooter>
          </DialogContent>
        </Dialog>
      </div>
    ),
    [asking, destination, goTo, markEdited, onOpenChange],
  );

  return { onOpenChange: guarded, leave, wrap };
}
