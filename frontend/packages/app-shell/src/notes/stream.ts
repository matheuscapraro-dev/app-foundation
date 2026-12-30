import { z } from "zod";
import type { QueryClient } from "@tanstack/react-query";
import { invalidateNotes } from "@foundation/app-shell/notes/api";

/** Os eventos de nota do stream; o app espalha no contrato dele (`defineStreamContract({ ...app, ...noteStreamSchemas })`). */
export const noteStreamSchemas = {
  /** As notas de um alvo mudaram (nova, corrigida, fixada, apagada). */
  "notes.changed": z.object({ target: z.string().min(1) }),
};

export type NoteStreamType = keyof typeof noteStreamSchemas;

/** Inscreve um ouvinte num evento do stream do app (o `on` do despachante dele). */
export type SubscribeToNoteStream = (type: NoteStreamType, listener: (data: unknown) => void) => void;

/**
 * As notas de um alvo mudaram em outra tela: a lista dele é relida. O recibo das menções (o aviso de
 * quem foi marcado chegou, foi visto, foi lido) vem pelos avisos: passe `() => invalidateNotes(queryClient)`
 * como `onReceiptsChanged` de `reactToNotificationEvents`.
 */
export function reactToNoteEvents(subscribe: SubscribeToNoteStream, queryClient: QueryClient): void {
  subscribe("notes.changed", (data) => {
    const parsed = noteStreamSchemas["notes.changed"].safeParse(data);
    void invalidateNotes(queryClient, parsed.success ? parsed.data.target : undefined);
  });
}
