// Onde o stream vira tela. Todo evento da empresa passa por aqui UMA vez e é entregue a quem se
// inscreveu para aquele tipo (cada feature diz o que fazer com os seus eventos, normalmente reler
// uma lista). As garantias, com prova em dispatcher.test.ts:
//
//  • **Nada cai no buraco.** O stream abre a partir do `streamSeq` de /auth/me, lido antes de
//    qualquer outro dado. O que acontecer depois disso chega como evento; se a conexão cair, o
//    servidor reenvia o que faltou a partir da última posição vista.
//  • **Nada entra duas vezes.** Evento com posição que não anda para a frente é descartado.
//  • **Quando não dá para retomar, a tela recarrega.** Se o servidor avisa que a posição ficou
//    velha demais (`reset`), tudo o que está em cache é relido em vez de remendado.
import type { QueryClient } from "@tanstack/react-query";
import type { AnyStreamEvent, StreamContract, StreamEventOf } from "@foundation/app-shell/stream/contract";
import type { OpenStream, RawStreamEvent, StreamHello } from "@foundation/app-shell/stream/transport";

/** Só depois desse tempo sem conexão a tela avisa: uma reconexão rápida não merece alarme. */
export const OFFLINE_NOTICE_DELAY_MS = 4_000;

export type StreamState = {
  /** O stream está ligado agora. */
  connected: boolean;
  /** Está sem conexão há tempo suficiente para valer um aviso na tela. */
  offline: boolean;
};

export type StreamDispatcherOptions = {
  /** O servidor recusou a conexão (pode ser a sessão que expirou): quem monta o app confere. */
  onRefused?: () => void;
  /** Caminho do stream na API (padrão `/api/v1/stream`). */
  path?: string;
};

/** O estado da conexão, para a tela assinar com `useSyncExternalStore` (ver `useStreamState`). */
export class StreamStateStore {
  private current: StreamState = { connected: false, offline: false };
  private readonly listeners = new Set<() => void>();

  get state(): StreamState {
    return this.current;
  }

  readonly subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  };

  readonly getSnapshot = (): StreamState => this.current;

  setState(update: (current: StreamState) => StreamState): void {
    const next = update(this.current);
    if (next.connected === this.current.connected && next.offline === this.current.offline) {
      return;
    }
    this.current = next;
    for (const listener of this.listeners) {
      listener();
    }
  }
}

type StoredListener = (event: AnyStreamEvent) => void;

export class StreamDispatcher<Event extends AnyStreamEvent = AnyStreamEvent> {
  readonly state = new StreamStateStore();

  private lastSeq = 0;
  private close: (() => void) | null = null;
  private offlineTimer: ReturnType<typeof setTimeout> | undefined;
  private readonly listeners = new Map<string, Set<StoredListener>>();

  constructor(
    private readonly queryClient: QueryClient,
    private readonly contract: StreamContract<Event>,
    private readonly open: OpenStream,
    private readonly options: StreamDispatcherOptions = {},
  ) {}

  /** Liga o stream, uma vez. Chamado ao entrar na área logada, antes de as telas carregarem. */
  start(since: number): void {
    if (this.close) {
      return;
    }
    this.lastSeq = since;
    this.scheduleOfflineNotice();
    this.close = this.open({
      since,
      eventTypes: this.contract.eventTypes,
      path: this.options.path,
      handlers: {
        onOpen: (hello) => this.opened(hello),
        onEvent: (event) => this.receive(event),
        onDown: () => this.down(),
        onRefused: () => this.options.onRefused?.(),
      },
    });
  }

  /** Desliga (saiu da área logada). As inscrições ficam: valem para a próxima sessão. */
  stop(): void {
    this.close?.();
    this.close = null;
    this.lastSeq = 0;
    clearTimeout(this.offlineTimer);
    this.state.setState(() => ({ connected: false, offline: false }));
  }

  /** Inscreve-se em um tipo de evento. Devolve o "parar de ouvir". */
  on<Type extends Event["type"]>(
    type: Type,
    listener: (event: StreamEventOf<Event, Type>) => void,
  ): () => void {
    const stored = listener as unknown as StoredListener;
    const listeners = this.listeners.get(type) ?? new Set<StoredListener>();
    listeners.add(stored);
    this.listeners.set(type, listeners);
    return () => listeners.delete(stored);
  }

  private opened(hello: StreamHello): void {
    clearTimeout(this.offlineTimer);
    this.state.setState(() => ({ connected: true, offline: false }));

    if (hello.reset) {
      // Não dá para saber o que mudou enquanto estivemos fora: relê tudo o que está em uso.
      this.lastSeq = hello.seq;
      void this.queryClient.invalidateQueries();
    }
  }

  private down(): void {
    if (this.state.state.connected) {
      this.state.setState((current) => ({ ...current, connected: false }));
      this.scheduleOfflineNotice();
    }
  }

  /** Se a conexão não (re)abrir em alguns segundos, a tela passa a avisar. */
  private scheduleOfflineNotice(): void {
    clearTimeout(this.offlineTimer);
    this.offlineTimer = setTimeout(
      () => this.state.setState((current) => (current.connected ? current : { ...current, offline: true })),
      OFFLINE_NOTICE_DELAY_MS,
    );
  }

  private receive(raw: RawStreamEvent): void {
    if (raw.seq <= this.lastSeq) {
      return;
    }
    this.lastSeq = raw.seq;

    const event = this.contract.parse(raw);
    if (!event) {
      return;
    }

    for (const listener of this.listeners.get(event.type) ?? []) {
      try {
        listener(event);
      } catch (error) {
        // Um ouvinte com defeito não cala os outros.
        console.error(`Falha ao tratar o evento ${event.type} do stream`, error);
      }
    }
  }
}
