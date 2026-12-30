import { useEffect, useState } from "react";

/** Espera a pessoa parar de digitar antes de buscar: uma busca por pausa, não uma por tecla. */
export function useSettled(value: string, delay = 250): string {
  const [settled, setSettled] = useState(value);
  useEffect(() => {
    const timer = setTimeout(() => setSettled(value), delay);
    return () => clearTimeout(timer);
  }, [value, delay]);
  return settled;
}
