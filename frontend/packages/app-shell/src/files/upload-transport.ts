// Como os bytes de um arquivo chegam ao storage: um PUT no link assinado que a API entregou. Por
// XMLHttpRequest porque o fetch ainda não dá o progresso do envio em todos os navegadores. Atrás de
// uma função só, para o envio em partes (arquivos grandes) entrar depois sem mexer na tela.
import { apiUrl } from "@foundation/app-shell/http/client";
import type { UploadTarget } from "@foundation/app-shell/files/types";

export type UploadProgress = (percent: number) => void;

/** O envio falhou no caminho até o storage (rede, link vencido, recusa do storage). */
export class UploadTransportError extends Error {
  constructor(
    message: string,
    readonly status: number,
  ) {
    super(message);
    this.name = "UploadTransportError";
  }
}

/**
 * Manda o arquivo para o link. Endereço relativo é da própria API (o storage em disco do
 * desenvolvimento); absoluto é o storage (R2). Sem cookie: o link já é a autorização, e o storage
 * de outra origem recusaria um pedido com credencial.
 */
export function putFile(
  target: UploadTarget,
  file: Blob,
  { signal, onProgress }: { signal?: AbortSignal; onProgress?: UploadProgress } = {},
): Promise<void> {
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    const url = /^https?:\/\//.test(target.url) ? target.url : apiUrl(target.url);
    xhr.open(target.method, url);
    xhr.withCredentials = false;
    for (const [name, value] of Object.entries(target.headers)) {
      xhr.setRequestHeader(name, value);
    }

    xhr.upload.onprogress = (event) => {
      if (event.lengthComputable) onProgress?.((event.loaded / event.total) * 100);
    };
    xhr.onload = () => {
      if (xhr.status >= 200 && xhr.status < 300) {
        onProgress?.(100);
        resolve();
      } else {
        reject(new UploadTransportError("O arquivo não foi aceito no envio. Tente de novo.", xhr.status));
      }
    };
    // Link vencido no storage de outra origem chega aqui (o 403 vem sem CORS e o navegador esconde),
    // e também a rede caída ou um proxy/antivírus que barra o endereço do storage.
    xhr.onerror = () =>
      reject(
        new UploadTransportError(
          "Não foi possível enviar o arquivo. Confira a sua conexão e tente de novo.",
          0,
        ),
      );
    xhr.onabort = () => reject(new DOMException("Envio cancelado.", "AbortError"));

    if (signal?.aborted) {
      reject(new DOMException("Envio cancelado.", "AbortError"));
      return;
    }
    signal?.addEventListener("abort", () => xhr.abort(), { once: true });
    xhr.send(file);
  });
}
