import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { configureShellApi } from "@foundation/app-shell/http/client";
import { openEventStream, type StreamHandlers } from "@foundation/app-shell/stream/transport";

/** Um EventSource que a prova controla: abre, entrega eventos, cai ou é recusado. */
class FakeEventSource {
  static readonly CONNECTING = 0;
  static readonly OPEN = 1;
  static readonly CLOSED = 2;
  static instances: FakeEventSource[] = [];

  readyState = FakeEventSource.CONNECTING;
  private readonly listeners = new Map<string, ((message: MessageEvent) => void)[]>();

  constructor(
    readonly url: string,
    readonly init?: EventSourceInit,
  ) {
    FakeEventSource.instances.push(this);
  }

  addEventListener(type: string, listener: (message: MessageEvent) => void) {
    this.listeners.set(type, [...(this.listeners.get(type) ?? []), listener]);
  }

  close() {
    this.readyState = FakeEventSource.CLOSED;
  }

  emit(type: string, data: unknown, lastEventId = "") {
    this.readyState = FakeEventSource.OPEN;
    const message = {
      data: typeof data === "string" ? data : JSON.stringify(data),
      lastEventId,
    } as MessageEvent;
    for (const listener of this.listeners.get(type) ?? []) {
      listener(message);
    }
  }

  /** A conexão caiu; o navegador vai reconectar sozinho (volta a CONNECTING). */
  drop() {
    this.fail(FakeEventSource.CONNECTING);
  }

  /** O servidor respondeu com erro (401, 429, 500): o navegador desiste. */
  refuse() {
    this.fail(FakeEventSource.CLOSED);
  }

  private fail(readyState: number) {
    this.readyState = readyState;
    for (const listener of this.listeners.get("error") ?? []) {
      listener({} as MessageEvent);
    }
  }
}

const latest = () => FakeEventSource.instances.at(-1)!;

function open(since = 0) {
  const handlers = {
    onOpen: vi.fn(),
    onEvent: vi.fn(),
    onDown: vi.fn(),
    onRefused: vi.fn(),
  } satisfies StreamHandlers;
  const close = openEventStream({ since, eventTypes: ["contact.created"], handlers });
  return { handlers, close };
}

describe("openEventStream", () => {
  beforeEach(() => {
    FakeEventSource.instances = [];
    vi.stubGlobal("EventSource", FakeEventSource);
    vi.useFakeTimers();
    vi.spyOn(Math, "random").mockReturnValue(0.5);
    configureShellApi({ baseUrl: "https://api.exemplo.com" });
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
    configureShellApi();
  });

  it("abre a partir da posição informada, com o cookie de sessão", () => {
    open(42);

    expect(latest().url).toBe("https://api.exemplo.com/api/v1/stream?since=42");
    expect(latest().init).toEqual({ withCredentials: true });
  });

  it("avisa quando abre e entrega os eventos conhecidos com a posição de cada um", () => {
    const { handlers } = open(3);

    latest().emit("hello", { seq: 3, reset: false }, "3");
    latest().emit("contact.created", { contactId: "c1" }, "4");

    expect(handlers.onOpen).toHaveBeenCalledExactlyOnceWith({ seq: 3, reset: false });
    expect(handlers.onEvent).toHaveBeenCalledExactlyOnceWith({
      type: "contact.created",
      seq: 4,
      data: { contactId: "c1" },
    });
  });

  it("ignora eventos que o app não conhece (uma API mais nova) e eventos sem posição", () => {
    const { handlers } = open();

    latest().emit("deal.created", { dealId: "d1" }, "1");
    latest().emit("contact.created", { contactId: "c1" }, "");

    expect(handlers.onEvent).not.toHaveBeenCalled();
  });

  it("queda de conexão: avisa e deixa o navegador reconectar sozinho", () => {
    const { handlers } = open();
    latest().emit("hello", { seq: 0, reset: false }, "0");

    latest().drop();

    expect(handlers.onDown).toHaveBeenCalledOnce();
    expect(handlers.onRefused).not.toHaveBeenCalled();
    expect(FakeEventSource.instances).toHaveLength(1);
  });

  it("conexão recusada: avisa e tenta de novo, cada vez mais espaçado, da última posição vista", () => {
    const { handlers } = open(5);
    latest().emit("hello", { seq: 5, reset: false }, "5");
    latest().emit("contact.created", { contactId: "c1" }, "6");
    latest().emit("ping", {}, "9");

    latest().refuse();
    expect(handlers.onRefused).toHaveBeenCalledOnce();
    expect(FakeEventSource.instances).toHaveLength(1);

    vi.advanceTimersByTime(1_000);
    expect(FakeEventSource.instances).toHaveLength(2);
    expect(latest().url).toContain("since=9");

    latest().refuse();
    vi.advanceTimersByTime(1_999);
    expect(FakeEventSource.instances).toHaveLength(2);
    vi.advanceTimersByTime(1);
    expect(FakeEventSource.instances).toHaveLength(3);
  });

  it("depois de reabrir, a espera entre tentativas volta ao começo", () => {
    open();
    latest().refuse();
    vi.advanceTimersByTime(1_000);
    latest().refuse();
    vi.advanceTimersByTime(2_000);
    latest().emit("hello", { seq: 0, reset: false }, "0");

    latest().refuse();
    vi.advanceTimersByTime(1_000);

    expect(FakeEventSource.instances).toHaveLength(4);
  });

  it("se a rede volta durante a espera, tenta na hora", () => {
    open();
    latest().refuse();

    globalThis.dispatchEvent(new Event("online"));

    expect(FakeEventSource.instances).toHaveLength(2);
  });

  it("repassa o pedido de recarregar os dados", () => {
    const { handlers } = open(999);

    latest().emit("hello", { seq: 12, reset: true }, "12");

    expect(handlers.onOpen).toHaveBeenCalledExactlyOnceWith({ seq: 12, reset: true });
  });

  it("fechar encerra a conexão e cancela a tentativa pendente", () => {
    const { handlers, close } = open();
    latest().refuse();

    close();
    vi.advanceTimersByTime(60_000);
    globalThis.dispatchEvent(new Event("online"));

    expect(FakeEventSource.instances).toHaveLength(1);
    expect(handlers.onRefused).toHaveBeenCalledOnce();
  });

  it("silêncio demais (conexão morta sem aviso): troca por outra conexão, da última posição", () => {
    const { handlers } = open(5);
    const first = latest();
    first.emit("hello", { seq: 5, reset: false, heartbeatMs: 1_000 }, "5");
    first.emit("ping", {}, "8");

    // Limite = dois sinais de vida perdidos + 5 s de folga.
    vi.advanceTimersByTime(6_999);
    expect(FakeEventSource.instances).toHaveLength(1);
    expect(handlers.onDown).not.toHaveBeenCalled();

    vi.advanceTimersByTime(1);

    expect(handlers.onDown).toHaveBeenCalledOnce();
    expect(first.readyState).toBe(FakeEventSource.CLOSED);
    expect(FakeEventSource.instances).toHaveLength(2);
    expect(latest().url).toContain("since=8");
  });

  it("enquanto chegam sinais de vida, a conexão fica", () => {
    const { handlers } = open();
    latest().emit("hello", { seq: 0, reset: false, heartbeatMs: 1_000 }, "0");

    for (let tick = 0; tick < 20; tick++) {
      vi.advanceTimersByTime(5_000);
      latest().emit("ping", {}, "0");
    }

    expect(FakeEventSource.instances).toHaveLength(1);
    expect(handlers.onDown).not.toHaveBeenCalled();
  });

  it("uma conexão que nunca responde também é trocada", () => {
    open();

    vi.advanceTimersByTime(45_000);

    expect(FakeEventSource.instances).toHaveLength(2);
  });
});
