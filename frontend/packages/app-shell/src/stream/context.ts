import { createContext, use, useSyncExternalStore } from "react";
import type { AnyStreamEvent } from "@foundation/app-shell/stream/contract";
import type { StreamDispatcher, StreamState } from "@foundation/app-shell/stream/dispatcher";

/** O despachante do stream, criado uma vez com o app. Quem preenche é a composição do app. */
export const StreamContext = createContext<StreamDispatcher | null>(null);

/**
 * O despachante do app. O app costuma reexportar com o tipo dos eventos dele:
 * `export const useStream = () => useShellStream<AppStreamEvent>()`.
 */
export function useStream<Event extends AnyStreamEvent = AnyStreamEvent>(): StreamDispatcher<Event> {
  const stream = use(StreamContext);
  if (!stream) {
    throw new Error("useStream só pode ser usado dentro do app montado.");
  }
  return stream as unknown as StreamDispatcher<Event>;
}

/** Um pedaço do estado da conexão (ex.: se vale avisar que está sem tempo real). */
export function useStreamState<Selected>(select: (state: StreamState) => Selected): Selected {
  const { state } = useStream();
  return select(useSyncExternalStore(state.subscribe, state.getSnapshot, state.getSnapshot));
}
