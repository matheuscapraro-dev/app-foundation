import { useCallback, useEffect, useRef, useState } from "react";
import { readDraft, sweepDrafts, writeDraft, type StoredDraft } from "@foundation/ui/lib/form-draft";

let swept = false;

type FormDraft<T> = {
  /** O rascunho que ficou de outra visita, enquanto a pessoa não decide (retomar ou descartar). */
  pending: StoredDraft<T> | null;
  /**
   * Guarda o que está na tela (com um pequeno atraso). `null` quando não há nada a guardar (o
   * formulário está igual ao que veio do servidor).
   */
  save: (value: T | null) => void;
  /** A pessoa retomou: devolve o valor guardado e tira o aviso (o rascunho segue guardado até salvar). */
  resume: () => T | null;
  /** Salvou ou descartou: apaga o rascunho. */
  clear: () => void;
};

/**
 * Rascunho de um formulário longo neste aparelho. `key` identifica o formulário, o registro e a pessoa
 * (`orcamento.<usuário>.<item>`); sem chave, não guarda nada. `parse` confere o que foi lido e devolve
 * `null` para o que a tela não entende mais.
 *
 * A tela chama `save` a cada mudança, mostra o `DraftNotice` enquanto há `pending` e chama `clear`
 * depois de salvar. O rascunho de outra visita não é sobrescrito enquanto a pessoa não mexe em nada.
 */
export function useFormDraft<T>(key: string | undefined, parse: (raw: unknown) => T | null): FormDraft<T> {
  const [pending, setPending] = useState<StoredDraft<T> | null>(() => (key ? readDraft(key, parse) : null));
  const [pendingKey, setPendingKey] = useState(key);
  // Mudou de registro sem desmontar a tela: o aviso passa a ser o do registro novo.
  if (pendingKey !== key) {
    setPendingKey(key);
    setPending(key ? readDraft(key, parse) : null);
  }

  const hasPending = useRef(pending !== null);
  useEffect(() => {
    hasPending.current = pending !== null;
  }, [pending]);
  const timer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  const latest = useRef<{ key: string; value: T | null } | null>(null);

  const flush = useCallback(() => {
    clearTimeout(timer.current);
    if (latest.current) writeDraft(latest.current.key, latest.current.value);
    latest.current = null;
  }, []);

  useEffect(() => {
    if (!swept) {
      swept = true;
      sweepDrafts();
    }
    // Fechar a aba no meio do atraso não pode perder a última digitação.
    window.addEventListener("pagehide", flush);
    return () => {
      window.removeEventListener("pagehide", flush);
      flush();
    };
  }, [flush]);

  const save = useCallback(
    (value: T | null) => {
      if (!key) return;
      // Nada digitado nesta visita: o rascunho que espera a decisão da pessoa fica como está.
      if (value === null && hasPending.current) return;
      if (value !== null && hasPending.current) setPending(null);
      latest.current = { key, value };
      clearTimeout(timer.current);
      timer.current = setTimeout(flush, 400);
    },
    [key, flush],
  );

  const resume = useCallback(() => {
    const value = pending?.value ?? null;
    setPending(null);
    return value;
  }, [pending]);

  const clear = useCallback(() => {
    clearTimeout(timer.current);
    latest.current = null;
    setPending(null);
    if (key) writeDraft(key, null);
  }, [key]);

  return { pending, save, resume, clear };
}

type AutoDraft<T> = Pick<FormDraft<T>, "resume" | "clear"> & {
  /** Quando o rascunho de outra visita foi guardado; é o que o `DraftNotice` recebe. */
  savedAt: Date | undefined;
};

/**
 * O {@link useFormDraft} para o formulário feito de vários `useState`: a tela junta os valores num objeto
 * e ele é guardado sempre que ficar diferente de como a tela abriu. Voltou ao que era, o rascunho some.
 */
export function useAutoDraft<T>(
  key: string | undefined,
  values: T,
  parse: (raw: unknown) => T | null,
): AutoDraft<T> {
  const { pending, save, resume, clear } = useFormDraft(key, parse);
  const serialized = JSON.stringify(values);
  const [initial] = useState(serialized);

  useEffect(() => {
    save(serialized === initial ? null : (JSON.parse(serialized) as T));
  }, [save, serialized, initial]);

  return { savedAt: pending?.savedAt, resume, clear };
}
