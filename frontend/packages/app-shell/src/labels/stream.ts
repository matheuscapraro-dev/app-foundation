import { z } from "zod";
import type { QueryClient } from "@tanstack/react-query";
import { invalidateLabels } from "@foundation/app-shell/labels/api";

/** Os eventos de etiqueta do stream; o app espalha no contrato dele (`{ ...app, ...labelStreamSchemas }`). */
export const labelStreamSchemas = {
  /** O catálogo mudou (etiqueta ou grupo criado, renomeado, recolorido, tirado). Nada vai junto. */
  "labels.changed": z.object({}).loose(),
};

export type LabelStreamType = keyof typeof labelStreamSchemas;

/** Inscreve um ouvinte num evento do stream do app (o `on` do despachante dele). */
export type SubscribeToLabelStream = (type: LabelStreamType, listener: (data: unknown) => void) => void;

/**
 * Alguém mexeu nas etiquetas: o catálogo é relido, e `onChanged` relê o que o app mostra com nome e cor
 * (as listas de registros).
 */
export function reactToLabelEvents(
  subscribe: SubscribeToLabelStream,
  queryClient: QueryClient,
  onChanged?: () => void,
): void {
  subscribe("labels.changed", () => {
    void invalidateLabels(queryClient);
    onChanged?.();
  });
}
