import { type QueryClient } from "@tanstack/react-query";
import { reactToLabelEvents } from "@foundation/app-shell/labels/stream";
import { type StreamDispatcher } from "@/features/stream/dispatcher";

/**
 * Alguém mexeu nas etiquetas: o catálogo é relido (pela casca). Lista nova com etiquetas relê as dela
 * aqui, no terceiro argumento (elas trazem o nome e a cor de cada etiqueta).
 */
export function reactToAppLabelEvents(stream: StreamDispatcher, queryClient: QueryClient): void {
  reactToLabelEvents((type, listener) => stream.on(type, (event) => listener(event.data)), queryClient);
}
