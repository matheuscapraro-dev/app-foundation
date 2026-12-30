// O stream de eventos da API (Server-Sent Events, por padrão em GET /api/v1/stream, o MapFoundationStream da
// plataforma). Aqui mora só o transporte:
// abrir, acompanhar a posição e reconectar. O que cada evento significa é assunto do app.
//
// O navegador já reconecta sozinho quando a conexão cai, mandando a última posição vista. Há dois
// casos em que ele NÃO se vira, e a tentativa é nossa:
//  • o servidor recusa a conexão (sessão expirada, limite de abas, erro 5xx): tentamos de novo,
//    cada vez mais espaçado;
//  • a conexão morre sem avisar (um proxy no caminho segura a ponta de cá aberta): o servidor
//    manda sinais de vida de tempos em tempos, e silêncio demais faz abrir outra conexão.
import { apiUrl } from "@foundation/app-shell/http/client";

export type StreamHello = {
  /** Posição a partir da qual os eventos virão. */
  seq: number;
  /** A posição pedida não pôde ser retomada: recarregue os dados que estão na tela. */
  reset: boolean;
};

export type RawStreamEvent = {
  type: string;
  /** Posição do evento no stream da empresa (cresce de 1 em 1). */
  seq: number;
  data: unknown;
};

export type StreamHandlers = {
  /** A conexão abriu (ou reabriu) e o servidor disse de onde vai continuar. */
  onOpen: (hello: StreamHello) => void;
  onEvent: (event: RawStreamEvent) => void;
  /** A conexão caiu. Já há uma nova tentativa a caminho. */
  onDown: () => void;
  /** O servidor recusou a conexão; pode ser a sessão que expirou. Haverá nova tentativa. */
  onRefused?: () => void;
};

export type StreamOptions = {
  /** Posição já vista: o `streamSeq` de /auth/me, lido antes de qualquer outro dado. */
  since: number;
  /** Nomes dos eventos que o app conhece. O que não estiver aqui é ignorado. */
  eventTypes: readonly string[];
  handlers: StreamHandlers;
  /** Caminho do stream na API (padrão `/api/v1/stream`), com o endereço de `configureShellApi`. */
  path?: string;
};

/** Abre o stream e devolve a função que o fecha. */
export type OpenStream = (options: StreamOptions) => () => void;

const DEFAULT_PATH = "/api/v1/stream";
const HELLO_EVENT = "hello";
const PING_EVENT = "ping";
const RETRY_DELAYS_MS = [1_000, 2_000, 5_000, 10_000, 30_000];

/** Intervalo de sinal de vida assumido até o servidor informar o dele no `hello`. */
const DEFAULT_HEARTBEAT_MS = 20_000;

/** Quanto silêncio é "morreu": dois sinais de vida perdidos, mais uma folga para a rede. */
const silenceLimit = (heartbeatMs: number) => heartbeatMs * 2 + 5_000;

function parseJson(text: string): unknown {
  try {
    return JSON.parse(text);
  } catch {
    return undefined;
  }
}

function parseSeq(value: string): number | undefined {
  const seq = Number(value);
  return value !== "" && Number.isSafeInteger(seq) && seq >= 0 ? seq : undefined;
}

type HelloBody = Partial<StreamHello> & { heartbeatMs?: unknown };

export const openEventStream: OpenStream = ({ since, eventTypes, handlers, path = DEFAULT_PATH }) => {
  let source: EventSource | null = null;
  let retryTimer: ReturnType<typeof setTimeout> | undefined;
  let silenceTimer: ReturnType<typeof setTimeout> | undefined;
  let heartbeatMs = DEFAULT_HEARTBEAT_MS;
  let position = since;
  let refusals = 0;
  let closed = false;

  const advance = (lastEventId: string): number | undefined => {
    const seq = parseSeq(lastEventId);
    if (seq !== undefined) {
      position = seq;
    }
    return seq;
  };

  /** Qualquer mensagem prova que a conexão está viva e reinicia a contagem do silêncio. */
  const alive = () => {
    clearTimeout(silenceTimer);
    silenceTimer = setTimeout(onSilence, silenceLimit(heartbeatMs));
  };

  const onSilence = () => {
    if (closed) {
      return;
    }
    // A conexão parece aberta, mas ninguém fala do outro lado: troca por uma nova, da última posição.
    handlers.onDown();
    source?.close();
    connect();
  };

  const connect = () => {
    const current = new EventSource(apiUrl(`${path}?since=${position}`), { withCredentials: true });
    source = current;
    alive();

    current.addEventListener(HELLO_EVENT, (message) => {
      const hello = parseJson(message.data) as HelloBody | undefined;
      if (typeof hello?.seq !== "number") {
        return;
      }
      if (typeof hello.heartbeatMs === "number" && hello.heartbeatMs > 0) {
        heartbeatMs = hello.heartbeatMs;
      }
      alive();
      refusals = 0;
      position = hello.seq;
      handlers.onOpen({ seq: hello.seq, reset: hello.reset === true });
    });

    // O sinal de vida carrega a posição: ela anda mesmo quando o evento não era para este usuário.
    current.addEventListener(PING_EVENT, (message) => {
      alive();
      advance(message.lastEventId);
    });

    for (const type of eventTypes) {
      current.addEventListener(type, (message) => {
        alive();
        const seq = advance(message.lastEventId);
        if (seq !== undefined) {
          handlers.onEvent({ type, seq, data: parseJson(message.data) });
        }
      });
    }

    current.addEventListener("error", () => {
      if (closed || source !== current) {
        return;
      }
      handlers.onDown();

      // CONNECTING: o navegador já está reconectando sozinho. CLOSED: o servidor recusou.
      if (current.readyState === EventSource.CLOSED) {
        current.close();
        source = null;
        clearTimeout(silenceTimer);
        handlers.onRefused?.();
        const delay = RETRY_DELAYS_MS[Math.min(refusals, RETRY_DELAYS_MS.length - 1)]!;
        refusals += 1;
        // Um pouco de acaso para as abas não voltarem todas no mesmo instante.
        retryTimer = setTimeout(connect, delay * (0.75 + Math.random() * 0.5));
      }
    });
  };

  // Se a rede voltou enquanto esperávamos para tentar de novo, tenta já.
  const onOnline = () => {
    if (!closed && source === null) {
      clearTimeout(retryTimer);
      connect();
    }
  };

  globalThis.addEventListener?.("online", onOnline);
  connect();

  return () => {
    closed = true;
    clearTimeout(retryTimer);
    clearTimeout(silenceTimer);
    globalThis.removeEventListener?.("online", onOnline);
    source?.close();
    source = null;
  };
};
