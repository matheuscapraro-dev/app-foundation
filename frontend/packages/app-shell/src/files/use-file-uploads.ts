import { useCallback, useEffect, useRef, useState } from "react";
import { ApiError, errorMessage } from "@foundation/app-shell/http/errors";
import { UploadTransportError, type UploadProgress } from "./upload-transport";

/** Em que pé está um arquivo da fila. */
export type UploadStatus = "queued" | "uploading" | "processing" | "error";

export type UploadItem = {
  id: string;
  file: File;
  status: UploadStatus;
  /** De 0 a 100, durante o envio dos bytes. */
  progress: number;
  error?: string;
};

/**
 * O envio de um arquivo, de ponta a ponta, como o dono do arquivo o faz (pedir o link, mandar os
 * bytes, confirmar). Avisa o progresso e quando os bytes terminaram (a confirmação vem depois).
 */
export type UploadRunner = (
  file: File,
  options: { signal: AbortSignal; onProgress: UploadProgress; onSent: () => void },
) => Promise<void>;

/** Quantos arquivos sobem ao mesmo tempo: o bastante para não esperar, sem disputar a banda. */
const CONCURRENCY = 3;

let nextId = 0;

/**
 * A fila de envio de arquivos: cada um passa por na fila → enviando (com %) → conferindo → pronto
 * (sai da fila) ou erro (fica, com a mensagem e "tentar de novo"). Até três ao mesmo tempo, cada
 * um cancelável. Enquanto houver envio em andamento, sair da página pede confirmação.
 *
 * `reject` dá o motivo de recusar um arquivo antes de enviar (tamanho, tipo); o arquivo entra na
 * fila já com o erro, para a pessoa ver qual foi e por quê.
 *
 * A fila mora numa ref (é ela quem decide o que começa) e o estado é a cópia que a tela desenha:
 * os envios começam nas ações (adicionar, tentar de novo, um terminar), não num efeito.
 */
export function useFileUploads(run: UploadRunner, reject?: (file: File) => string | null) {
  const [items, setItems] = useState<UploadItem[]>([]);
  const queue = useRef<UploadItem[]>([]);
  const controllers = useRef(new Map<string, AbortController>());
  const runRef = useRef(run);
  useEffect(() => {
    runRef.current = run;
  });

  const publish = useCallback(() => setItems([...queue.current]), []);

  const change = useCallback(
    (id: string, patch: Partial<UploadItem>) => {
      queue.current = queue.current.map((item) => (item.id === id ? { ...item, ...patch } : item));
      publish();
    },
    [publish],
  );

  const drop = useCallback(
    (id: string) => {
      controllers.current.get(id)?.abort();
      controllers.current.delete(id);
      queue.current = queue.current.filter((item) => item.id !== id);
      publish();
    },
    [publish],
  );

  // Começa os que estão na fila, respeitando o limite de envios simultâneos.
  const pump = useCallback(
    function pumpQueue() {
      const active = queue.current.filter(
        (item) => item.status === "uploading" || item.status === "processing",
      ).length;
      const waiting = queue.current.filter((item) => item.status === "queued");

      for (const item of waiting.slice(0, Math.max(0, CONCURRENCY - active))) {
        const controller = new AbortController();
        controllers.current.set(item.id, controller);
        change(item.id, { status: "uploading", progress: 0, error: undefined });

        runRef
          .current(item.file, {
            signal: controller.signal,
            onProgress: (progress) => change(item.id, { progress }),
            onSent: () => change(item.id, { status: "processing", progress: 100 }),
          })
          .then(() => {
            controllers.current.delete(item.id);
            queue.current = queue.current.filter((candidate) => candidate.id !== item.id);
            publish();
            pumpQueue();
          })
          .catch((error: unknown) => {
            controllers.current.delete(item.id);
            if (!controller.signal.aborted)
              change(item.id, { status: "error", error: failureMessage(error) });
            pumpQueue();
          });
      }
    },
    [change, publish],
  );

  const busy = items.some((item) => item.status !== "error");
  useEffect(() => {
    if (!busy) return;
    const warn = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [busy]);

  // Sair da tela cancela o que estiver subindo.
  useEffect(() => {
    const pending = controllers.current;
    return () => {
      for (const controller of pending.values()) controller.abort();
    };
  }, []);

  const add = useCallback(
    (files: readonly File[]) => {
      const added = files.map<UploadItem>((file) => {
        const reason = reject?.(file) ?? null;
        return {
          id: `upload-${++nextId}`,
          file,
          status: reason ? "error" : "queued",
          progress: 0,
          error: reason ?? undefined,
        };
      });
      queue.current = [...queue.current, ...added];
      publish();
      pump();
    },
    [reject, publish, pump],
  );

  /** Tenta de novo um que falhou (pede outro link: o anterior pode ter vencido). */
  const retry = useCallback(
    (id: string) => {
      const item = queue.current.find((candidate) => candidate.id === id);
      if (!item || item.status !== "error" || reject?.(item.file)) return;
      change(id, { status: "queued", progress: 0, error: undefined });
      pump();
    },
    [reject, change, pump],
  );

  const cancel = useCallback(
    (id: string) => {
      drop(id);
      pump();
    },
    [drop, pump],
  );

  return { items, add, retry, cancel, dismiss: drop, busy };
}

/**
 * O motivo que a pessoa entende: o do arquivo, quando a API recusou o arquivo; o do caminho até o
 * storage, quando os bytes não chegaram; senão, o geral.
 */
function failureMessage(error: unknown): string {
  if (error instanceof UploadTransportError) return error.message;
  return error instanceof ApiError && error.fieldErrors.file?.[0]
    ? error.fieldErrors.file[0]
    : errorMessage(error);
}
