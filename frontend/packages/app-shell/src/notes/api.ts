// Consultas e ações das notas de um alvo, pelas rotas da plataforma (/api/v1/notes). Cada ação relê a
// lista do alvo; o stream (`notes.changed`) relê a das outras telas abertas no mesmo alvo.
//
// As notas podem ser de outro app (as de um registro vistas em outro app, por exemplo): o app repassa as
// rotas de notas do outro por um caminho próprio (`MapFoundationServiceProxy`) e o painel recebe esse
// caminho (`NotesSource`). Sem fonte, valem as notas do próprio app.
import { queryOptions, useMutation, useQueryClient, type QueryClient } from "@tanstack/react-query";
import { createContext, useContext } from "react";
import { apiRequest, apiUrl } from "@foundation/app-shell/http/client";
import type { FilePolicy, FileUpload } from "@foundation/app-shell/files/types";
import type { MentionablePerson, NoteItem, NotesList } from "@foundation/app-shell/notes/types";

/** As rotas de notas do próprio app. */
export const NOTES_API = "/api/v1/notes";
const BASE = NOTES_API;

/** De onde vêm as notas: o caminho das rotas e se dá para anexar arquivos por ele. */
export type NotesSource = {
  /** O caminho das rotas de notas (`/api/v1/notes`, ou o repasse para as de outro app). */
  api: string;
  /** Anexar arquivo novo; ver e baixar os que já estão nas notas vale sempre. */
  uploads: boolean;
};

const OWN: NotesSource = { api: BASE, uploads: true };
const NotesSourceContext = createContext<NotesSource>(OWN);

/** Dá às notas de dentro a fonte delas (o `NotesPanel` faz isso com a prop `source`). */
export const NotesSourceProvider = NotesSourceContext.Provider;

/** A fonte das notas desta parte da tela. */
export const useNotesSource = (): NotesSource => useContext(NotesSourceContext);

export const noteKeys = {
  all: ["notes"] as const,
  lists: ["notes", "list"] as const,
  list: (target: string) => ["notes", "list", target] as const,
  mentionable: ["notes", "mentionable"] as const,
  /** Quem dá para marcar nas notas de outro app (a equipe dele, não a deste). */
  mentionableAt: (api: string) =>
    api === BASE ? noteKeys.mentionable : (["notes", "mentionable", api] as const),
  policy: ["notes", "upload-policy"] as const,
};

/** As notas de um alvo (`app/tipo/id`): fixadas primeiro, depois da mais nova para a mais antiga. */
export const notesOptions = (target: string, api: string = BASE) =>
  queryOptions({
    // O caminho vai no fim: reler pelo alvo (`invalidateNotes`) pega a lista de qualquer fonte.
    queryKey: [...noteKeys.list(target), api],
    queryFn: ({ signal }) =>
      apiRequest<NotesList>("GET", `${api}?target=${encodeURIComponent(target)}`, { signal }),
  });

/** Quem pode ser marcado nas notas de uma fonte: muda pouco, e a lista serve a todas as notas da tela. */
export const mentionableOptionsAt = (api: string) =>
  queryOptions({
    queryKey: noteKeys.mentionableAt(api),
    queryFn: ({ signal }) => apiRequest<MentionablePerson[]>("GET", `${api}/mentionable`, { signal }),
    staleTime: 5 * 60_000,
  });

/** Quem pode ser marcado nas notas do próprio app. */
export const mentionableOptions = mentionableOptionsAt(BASE);

/** Os tipos e o tamanho aceitos nos arquivos das notas. */
export const noteUploadPolicyOptions = queryOptions({
  queryKey: noteKeys.policy,
  queryFn: ({ signal }) => apiRequest<FilePolicy>("GET", `${BASE}/uploads/policy`, { signal }),
  staleTime: Infinity,
});

/** Relê as notas de um alvo (ou de todos). */
export function invalidateNotes(queryClient: QueryClient, target?: string): Promise<void> {
  return queryClient.invalidateQueries({ queryKey: target ? noteKeys.list(target) : noteKeys.lists });
}

/** Reserva o envio de um arquivo para uma nota do alvo. */
export const startNoteUpload = (target: string, file: File, signal?: AbortSignal) =>
  apiRequest<FileUpload>("POST", `${BASE}/uploads`, {
    body: { target, fileName: file.name, contentType: file.type || null, size: file.size },
    signal,
  });

/** O endereço que abre (imagem, PDF) ou baixa um arquivo de uma nota; a API confere e redireciona. */
export const noteFileUrl = (noteId: string, fileId: string, inline = true, api: string = BASE) =>
  apiUrl(`${api}/${noteId}/files/${fileId}${inline ? "?inline=true" : ""}`);

export type WriteNoteInput = { body: string; fileIds: string[] };
export type EditNoteInput = { id: string; body: string; fileIds?: string[] };

function useNoteMutation<Input, Output>(target: string, run: (api: string, input: Input) => Promise<Output>) {
  const queryClient = useQueryClient();
  const { api } = useNotesSource();
  return useMutation({
    mutationFn: (input: Input) => run(api, input),
    onSettled: () => invalidateNotes(queryClient, target),
  });
}

export const useWriteNote = (target: string) =>
  useNoteMutation(target, (api, { body, fileIds }: WriteNoteInput) =>
    apiRequest<NoteItem>("POST", api, { body: { target, body, fileIds } }),
  );

export const useEditNote = (target: string) =>
  useNoteMutation(target, (api, { id, body, fileIds }: EditNoteInput) =>
    apiRequest<NoteItem>("PUT", `${api}/${id}`, { body: fileIds ? { body, fileIds } : { body } }),
  );

export const usePinNote = (target: string) =>
  useNoteMutation(target, (api, { id, pinned }: { id: string; pinned: boolean }) =>
    apiRequest<NoteItem>("PUT", `${api}/${id}/pin`, { body: { pinned } }),
  );

export const useDeleteNote = (target: string) =>
  useNoteMutation(target, (api, id: string) => apiRequest<void>("DELETE", `${api}/${id}`));

/** Quem vê abriu as notas do alvo: as menções dele ali ficam lidas (o sino e o recibo de quem marcou mudam). */
export const useReadNoteMentions = (target: string) =>
  useNoteMutation(target, (api) => apiRequest<void>("POST", `${api}/read`, { body: { target } }));
