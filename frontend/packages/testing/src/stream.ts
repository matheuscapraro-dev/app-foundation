// O stream de mentira das provas: no lugar do EventSource, a prova decide quando a conexão abre,
// cai e que eventos chegam. É o par da API de mentira (MSW) para o tempo real.
import type { AnyStreamEvent } from "@foundation/app-shell/stream/contract";
import type { OpenStream, StreamHandlers } from "@foundation/app-shell/stream/transport";

type Payload<Event extends AnyStreamEvent, Type extends Event["type"]> = Extract<
  Event,
  { type: Type }
>["data"];

/** Passe ao `StreamDispatcher` do app no lugar do `openEventStream`. */
export function createFakeStream<Event extends AnyStreamEvent = AnyStreamEvent>({
  autoOpen = true,
}: { autoOpen?: boolean } = {}) {
  let handlers: StreamHandlers | null = null;
  let seq = 0;

  /** As posições (`since`) com que o app abriu o stream, na ordem. */
  const opened: number[] = [];

  const requireHandlers = (): StreamHandlers => {
    if (!handlers) {
      throw new Error("O app não abriu o stream (ou já fechou).");
    }
    return handlers;
  };

  const open: OpenStream = (options) => {
    opened.push(options.since);
    handlers = options.handlers;
    seq = options.since;
    if (autoOpen) {
      options.handlers.onOpen({ seq, reset: false });
    }
    return () => {
      handlers = null;
    };
  };

  return {
    open,
    opened,
    /** O app está com o stream aberto agora? */
    isOpen: () => handlers !== null,
    /** O servidor aceita a conexão (ou a reconexão). `reset` pede para a tela recarregar os dados. */
    accept(reset = false) {
      requireHandlers().onOpen({ seq, reset });
    },
    /** Chega um evento, na próxima posição. */
    emit<Type extends Event["type"]>(type: Type, data: Payload<Event, Type>) {
      seq += 1;
      requireHandlers().onEvent({ type, seq, data });
    },
    /** Chega um evento cru, do jeito que a rede entregaria (para nomes e conteúdos inesperados). */
    emitRaw(type: string, data: unknown, at?: number) {
      seq = at ?? seq + 1;
      requireHandlers().onEvent({ type, seq, data });
    },
    /** A conexão cai. */
    drop() {
      requireHandlers().onDown();
    },
    /** O servidor recusa a conexão (sessão expirada, limite de abas). */
    refuse() {
      const current = requireHandlers();
      current.onDown();
      current.onRefused?.();
    },
  };
}

export type FakeStream<Event extends AnyStreamEvent = AnyStreamEvent> = ReturnType<
  typeof createFakeStream<Event>
>;
