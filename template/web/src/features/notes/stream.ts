import { type QueryClient } from "@tanstack/react-query";
import { reactToNoteEvents } from "@foundation/app-shell/notes/stream";
import { type StreamDispatcher } from "@/features/stream/dispatcher";

/** As notas de um registro mudaram em outra tela: a lista dele é relida (pela casca). */
export function reactToAppNoteEvents(stream: StreamDispatcher, queryClient: QueryClient): void {
  reactToNoteEvents((type, listener) => stream.on(type, (event) => listener(event.data)), queryClient);
}
