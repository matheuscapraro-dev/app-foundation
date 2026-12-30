import { toast } from "sonner";
import { ApiError, errorMessage } from "@foundation/app-shell/http/errors";
import { getErrorReporter } from "@foundation/app-shell/lib/error-report";

/**
 * Mostra um erro em um aviso. Para falhas inesperadas do servidor inclui o código de suporte. Com o botão
 * Reportar ligado no app, o aviso oferece "Reportar", que abre o relato já com o erro e o trace juntos;
 * sem ele, o botão copia o id completo do trace, que é o que permite achar a requisição nos logs.
 */
export function notifyError(error: unknown): void {
  const message = errorMessage(error);

  if (error instanceof ApiError && error.status >= 500 && error.traceId) {
    const traceId = error.traceId;
    const report = getErrorReporter();
    if (report) {
      const code = error.code;
      toast.error(message, {
        description: `Código de suporte: ${error.supportCode}`,
        action: {
          label: "Reportar",
          onClick: () => report({ message, code, traceId }),
        },
      });
      return;
    }

    toast.error(message, {
      description: `Código de suporte: ${error.supportCode}`,
      action: {
        label: "Copiar código",
        onClick: () => void navigator.clipboard?.writeText(traceId),
      },
    });
    return;
  }

  toast.error(message);
}

/** Um aviso de falha já com o texto pronto (quando a tela decidiu a mensagem pelo código do erro). */
export function notifyFailure(message: string): void {
  toast.error(message);
}

/** Confirma uma ação. `action` põe um botão no aviso (ex.: "Desfazer"). */
export function notifySuccess(message: string, action?: { label: string; onClick: () => void }): void {
  toast.success(message, action ? { action } : undefined);
}

/**
 * Algo que acabou de acontecer e ainda dá para desfazer por um tempo (o e-mail que espera para sair):
 * o aviso fica na tela esse tempo, com o botão.
 */
export function notifyUndoable(message: string, onUndo: () => void, durationMs: number): void {
  toast.success(message, { duration: durationMs, action: { label: "Desfazer", onClick: onUndo } });
}

/**
 * Uma novidade que não é resultado de algo que a pessoa fez (alguém a chamou), com um atalho opcional.
 * `persistent` deixa o aviso na tela até a pessoa agir; `id` evita repeti-lo.
 */
export function notifyInfo(
  message: string,
  {
    persistent,
    ...options
  }: {
    id?: string;
    description?: string;
    persistent?: boolean;
    action?: { label: string; onClick: () => void };
  } = {},
): void {
  toast.info(message, persistent ? { ...options, duration: Infinity } : options);
}

/** Algo parou de funcionar e pede atenção (um canal desconectado), com um atalho opcional. */
export function notifyWarning(
  message: string,
  options: { description?: string; action?: { label: string; onClick: () => void } } = {},
): void {
  toast.warning(message, options);
}

/**
 * Algo demorado em andamento (preparar um ZIP): o aviso de "carregando" fica na tela até `done` ou
 * `fail` trocá-lo pelo resultado, no mesmo lugar.
 */
export function notifyProgress(message: string) {
  const id = toast.loading(message);
  return {
    done: (text: string, action?: { label: string; onClick: () => void }) =>
      void toast.success(text, { id, action }),
    fail: (error: unknown) =>
      void toast.error(typeof error === "string" ? error : errorMessage(error), { id }),
  };
}
