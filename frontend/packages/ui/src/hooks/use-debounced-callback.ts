import { useCallback, useEffect, useRef } from "react";

/**
 * Versão de `callback` que só executa depois de `delayMs` sem novas chamadas (ex.: buscar ao
 * parar de digitar). Sempre usa a versão mais recente de `callback`.
 */
export function useDebouncedCallback<Args extends unknown[]>(
  callback: (...args: Args) => void,
  delayMs: number,
) {
  const callbackRef = useRef(callback);
  const timeoutRef = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);

  useEffect(() => {
    callbackRef.current = callback;
  });

  useEffect(() => () => clearTimeout(timeoutRef.current), []);

  const cancel = useCallback(() => clearTimeout(timeoutRef.current), []);

  const run = useCallback(
    (...args: Args) => {
      clearTimeout(timeoutRef.current);
      timeoutRef.current = setTimeout(() => callbackRef.current(...args), delayMs);
    },
    [delayMs],
  );

  return { run, cancel };
}
