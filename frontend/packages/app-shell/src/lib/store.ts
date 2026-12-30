import { useSyncExternalStore } from "react";

/**
 * Um estado pequeno fora dos componentes, para o que qualquer tela abre sem passar "abrir" por props
 * (a paleta, a ajuda). Quem lê numa tela usa `useStoreValue`.
 */
export type SmallStore<State> = {
  get: () => State;
  set: (update: (current: State) => State) => void;
  subscribe: (listener: () => void) => () => void;
};

export function createSmallStore<State>(initial: State): SmallStore<State> {
  let state = initial;
  const listeners = new Set<() => void>();
  return {
    get: () => state,
    set: (update) => {
      const next = update(state);
      if (next !== state) {
        state = next;
        for (const listener of listeners) listener();
      }
    },
    subscribe: (listener) => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
  };
}

/** Um pedaço do estado, relido quando muda. `select` devolve um valor simples (não um objeto novo). */
export function useStoreValue<State, Selected>(
  store: SmallStore<State>,
  select: (state: State) => Selected,
): Selected {
  const snapshot = () => select(store.get());
  return useSyncExternalStore(store.subscribe, snapshot, snapshot);
}
