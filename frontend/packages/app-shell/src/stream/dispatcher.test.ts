import { QueryClient } from "@tanstack/react-query";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { z } from "zod";
import { defineStreamContract, type StreamEventFrom } from "@foundation/app-shell/stream/contract";
import { OFFLINE_NOTICE_DELAY_MS, StreamDispatcher } from "@foundation/app-shell/stream/dispatcher";
import type { OpenStream, StreamHandlers } from "@foundation/app-shell/stream/transport";

const schemas = { "contact.created": z.object({ contactId: z.string().min(1) }) };
const contract = defineStreamContract(schemas);
type TestEvent = StreamEventFrom<typeof schemas>;

/** O stream de mentira (o mesmo do @foundation/testing, que depende deste pacote). */
function createFakeStream({ autoOpen = true }: { autoOpen?: boolean } = {}) {
  let handlers: StreamHandlers | null = null;
  let seq = 0;
  const opened: number[] = [];
  const current = () => {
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
    isOpen: () => handlers !== null,
    accept: (reset = false) => current().onOpen({ seq, reset }),
    emit: (type: TestEvent["type"], data: TestEvent["data"]) => {
      seq += 1;
      current().onEvent({ type, seq, data });
    },
    emitRaw: (type: string, data: unknown, at?: number) => {
      seq = at ?? seq + 1;
      current().onEvent({ type, seq, data });
    },
    drop: () => current().onDown(),
    refuse: () => {
      current().onDown();
      current().onRefused?.();
    },
  };
}

function setup({ autoOpen = true } = {}) {
  const queryClient = new QueryClient();
  const fakeStream = createFakeStream({ autoOpen });
  const onRefused = vi.fn();
  const dispatcher = new StreamDispatcher(queryClient, contract, fakeStream.open, { onRefused });
  const received = vi.fn();
  dispatcher.on("contact.created", received);
  return { queryClient, fakeStream, dispatcher, received, onRefused };
}
describe("StreamDispatcher", () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it("abre o stream da posição informada, uma vez só", () => {
    const { dispatcher, fakeStream } = setup();

    dispatcher.start(7);
    dispatcher.start(9);

    expect(fakeStream.opened).toEqual([7]);
    expect(dispatcher.state.state).toEqual({ connected: true, offline: false });
  });

  it("entrega cada evento a quem se inscreveu no tipo dele", () => {
    const { dispatcher, fakeStream, received } = setup();
    dispatcher.start(7);

    fakeStream.emit("contact.created", { contactId: "c1" });

    expect(received).toHaveBeenCalledExactlyOnceWith({
      type: "contact.created",
      seq: 8,
      data: { contactId: "c1" },
    });
  });

  it("nada entra duas vezes: evento com posição já vista é descartado", () => {
    const { dispatcher, fakeStream, received } = setup();
    dispatcher.start(7);

    fakeStream.emitRaw("contact.created", { contactId: "antigo" }, 7);
    fakeStream.emitRaw("contact.created", { contactId: "novo" }, 8);
    fakeStream.emitRaw("contact.created", { contactId: "novo" }, 8);

    expect(received).toHaveBeenCalledOnce();
    expect(received.mock.calls[0]![0].data).toEqual({ contactId: "novo" });
  });

  it("evento que o app não entende é ignorado, mas a posição anda", () => {
    const { dispatcher, fakeStream, received } = setup();
    dispatcher.start(0);

    fakeStream.emitRaw("contact.created", { semId: true }, 1);
    fakeStream.emitRaw("contact.created", { contactId: "c1" }, 1);

    expect(received).not.toHaveBeenCalled();
  });

  it("um ouvinte com defeito não cala os outros", () => {
    const { dispatcher, fakeStream, received } = setup();
    const broken = vi.fn(() => {
      throw new Error("defeito");
    });
    vi.spyOn(console, "error").mockImplementation(() => {});
    dispatcher.on("contact.created", broken);
    const later = vi.fn();
    dispatcher.on("contact.created", later);
    dispatcher.start(0);

    fakeStream.emit("contact.created", { contactId: "c1" });

    expect(received).toHaveBeenCalledOnce();
    expect(broken).toHaveBeenCalledOnce();
    expect(later).toHaveBeenCalledOnce();
  });

  it("parar de ouvir funciona", () => {
    const { dispatcher, fakeStream } = setup();
    const listener = vi.fn();
    const stopListening = dispatcher.on("contact.created", listener);
    dispatcher.start(0);

    stopListening();
    fakeStream.emit("contact.created", { contactId: "c1" });

    expect(listener).not.toHaveBeenCalled();
  });

  it("quando o servidor não consegue retomar, relê tudo o que está em cache", () => {
    const { dispatcher, fakeStream, queryClient, received } = setup({ autoOpen: false });
    const invalidate = vi.spyOn(queryClient, "invalidateQueries");
    dispatcher.start(3);

    fakeStream.accept();
    expect(invalidate).not.toHaveBeenCalled();

    fakeStream.drop();
    fakeStream.accept(true);
    expect(invalidate).toHaveBeenCalledExactlyOnceWith();

    // E segue recebendo o que vier depois.
    fakeStream.emit("contact.created", { contactId: "c1" });
    expect(received).toHaveBeenCalledOnce();
  });

  it("queda rápida não vira aviso; queda longa vira, e some quando a conexão volta", () => {
    const { dispatcher, fakeStream } = setup();
    dispatcher.start(0);

    fakeStream.drop();
    vi.advanceTimersByTime(OFFLINE_NOTICE_DELAY_MS - 1);
    expect(dispatcher.state.state).toEqual({ connected: false, offline: false });

    fakeStream.accept();
    vi.advanceTimersByTime(OFFLINE_NOTICE_DELAY_MS);
    expect(dispatcher.state.state).toEqual({ connected: true, offline: false });

    fakeStream.drop();
    vi.advanceTimersByTime(OFFLINE_NOTICE_DELAY_MS);
    expect(dispatcher.state.state).toEqual({ connected: false, offline: true });

    fakeStream.accept();
    expect(dispatcher.state.state).toEqual({ connected: true, offline: false });
  });

  it("se a primeira conexão não abre, também avisa", () => {
    const { dispatcher } = setup({ autoOpen: false });
    dispatcher.start(0);

    vi.advanceTimersByTime(OFFLINE_NOTICE_DELAY_MS);

    expect(dispatcher.state.state).toEqual({ connected: false, offline: true });
  });

  it("conexão recusada chama quem monta o app (pode ser sessão expirada)", () => {
    const { dispatcher, fakeStream, onRefused } = setup();
    dispatcher.start(0);

    fakeStream.refuse();

    expect(onRefused).toHaveBeenCalledOnce();
  });

  it("desligar fecha a conexão, limpa o estado e permite ligar de novo em outra sessão", () => {
    const { dispatcher, fakeStream, received } = setup();
    dispatcher.start(40);
    fakeStream.drop();

    dispatcher.stop();
    vi.advanceTimersByTime(OFFLINE_NOTICE_DELAY_MS);

    expect(fakeStream.isOpen()).toBe(false);
    expect(dispatcher.state.state).toEqual({ connected: false, offline: false });

    // Outra empresa, com numeração própria e menor: os eventos dela não podem ser descartados.
    dispatcher.start(2);
    fakeStream.emit("contact.created", { contactId: "c1" });

    expect(fakeStream.opened).toEqual([40, 2]);
    expect(received).toHaveBeenCalledOnce();
  });
});
