import { http, HttpResponse } from "msw";
import type { FilePolicy } from "@foundation/app-shell/files/types";
import type { MentionablePerson, NoteItem } from "@foundation/app-shell/notes/types";
import { noContent, problem, unauthenticated } from "@foundation/testing/api";

/**
 * O estado das notas na API de mentira. O app passa o objeto de estado dele (com estes campos), para as
 * provas seguirem mudando `backend.notes` e `backend.me = null` como sempre.
 */
export interface NotesState {
  /** Quem está logado (com `id` e `name`); `null` = sem sessão (as rotas respondem 401). */
  me: { id: string; name: string } | null;
  notes: NoteItem[];
  /** Quem pode ser marcado (membros ativos). */
  mentionable: MentionablePerson[];
  /** Os alvos que quem está logado só lê (o campo de escrever some). */
  readOnlyTargets?: string[];
}

/** As regras dos arquivos das notas, como a plataforma devolve. */
export const notePolicy: FilePolicy = {
  purpose: "note.attachment",
  maxBytes: 50 * 1024 * 1024,
  accept: [".pdf", "application/pdf", ".png", "image/png", ".jpg", ".jpeg", "image/jpeg"],
  acceptedLabels: "PDF, PNG, JPG",
};

/** Uma nota já gravada, escrita por quem está logado, sem menção nem arquivo. */
export function exampleNote(overrides: Partial<NoteItem> & Pick<NoteItem, "target" | "body">): NoteItem {
  return {
    id: crypto.randomUUID(),
    pinned: false,
    author: null,
    createdAt: new Date().toISOString(),
    editedAt: null,
    mentioned: [],
    files: [],
    receipts: null,
    mentionsYouUnread: false,
    canEdit: true,
    ...overrides,
  };
}

const TOKEN = /<@([0-9a-f-]{36})>/gi;

/**
 * As rotas de notas da plataforma (`MapFoundationNotes`) na API de mentira: a lista de um alvo, escrever,
 * corrigir, apagar, fixar, ler as menções, quem pode ser marcado e o envio de arquivo (o link de envio
 * aponta para `*\/fake-storage/*`, que aceita qualquer PUT).
 */
export function noteHandlers(state: NotesState) {
  const canWrite = (target: string) => !(state.readOnlyTargets ?? []).includes(target);
  const mentionedIn = (body: string) =>
    [...body.matchAll(TOKEN)].flatMap((match) => {
      const person = state.mentionable.find((candidate) => candidate.id === match[1]);
      return person ? [{ id: person.id, name: person.name }] : [];
    });
  const find = (id: string) => state.notes.find((note) => note.id === id);

  return [
    http.get("*/api/v1/notes/mentionable", () =>
      state.me ? HttpResponse.json(state.mentionable) : unauthenticated(),
    ),

    http.get("*/api/v1/notes/uploads/policy", () =>
      state.me ? HttpResponse.json(notePolicy) : unauthenticated(),
    ),

    http.post("*/api/v1/notes/uploads", () => {
      if (!state.me) return unauthenticated();
      const fileId = crypto.randomUUID();
      return HttpResponse.json({
        fileId,
        upload: {
          url: `http://localhost/fake-storage/${fileId}`,
          method: "PUT",
          headers: {},
          expiresAt: new Date(Date.now() + 15 * 60_000).toISOString(),
        },
      });
    }),

    http.put("*/fake-storage/*", () => noContent()),

    http.post("*/api/v1/notes/read", async ({ request }) => {
      if (!state.me) return unauthenticated();
      const { target } = (await request.json()) as { target: string };
      for (const note of state.notes) if (note.target === target) note.mentionsYouUnread = false;
      return noContent();
    }),

    http.get("*/api/v1/notes", ({ request }) => {
      if (!state.me) return unauthenticated();
      const target = new URL(request.url).searchParams.get("target") ?? "";
      const items = state.notes
        .filter((note) => note.target === target)
        .sort((a, b) => Number(b.pinned) - Number(a.pinned) || b.createdAt.localeCompare(a.createdAt));
      return HttpResponse.json({ items, canWrite: canWrite(target) });
    }),

    http.post("*/api/v1/notes", async ({ request }) => {
      if (!state.me) return unauthenticated();
      const { target, body, fileIds } = (await request.json()) as {
        target: string;
        body: string;
        fileIds?: string[];
      };
      if (!canWrite(target))
        return problem(403, "notes.cannot_write", "Você pode ler as notas daqui, mas não escrever.");
      const note = exampleNote({
        target,
        body: body.trim(),
        author: { id: state.me.id, name: state.me.name },
        mentioned: mentionedIn(body),
        files: (fileIds ?? []).map((id) => ({
          id,
          fileName: "arquivo.pdf",
          contentType: "application/pdf",
          size: 1024,
          inline: true,
        })),
      });
      state.notes.push(note);
      return HttpResponse.json(note);
    }),

    http.put("*/api/v1/notes/:id/pin", async ({ params, request }) => {
      if (!state.me) return unauthenticated();
      const note = find(params.id as string);
      if (!note) return problem(404, "notes.not_found", "Nota não encontrada.");
      note.pinned = ((await request.json()) as { pinned: boolean }).pinned;
      return HttpResponse.json(note);
    }),

    http.put("*/api/v1/notes/:id", async ({ params, request }) => {
      if (!state.me) return unauthenticated();
      const note = find(params.id as string);
      if (!note) return problem(404, "notes.not_found", "Nota não encontrada.");
      if (!note.canEdit)
        return problem(403, "notes.not_author", "Só quem escreveu a nota pode alterá-la ou apagá-la.");
      const { body } = (await request.json()) as { body: string };
      Object.assign(note, {
        body: body.trim(),
        mentioned: mentionedIn(body),
        editedAt: new Date().toISOString(),
      });
      return HttpResponse.json(note);
    }),

    http.delete("*/api/v1/notes/:id", ({ params }) => {
      if (!state.me) return unauthenticated();
      const note = find(params.id as string);
      if (!note) return problem(404, "notes.not_found", "Nota não encontrada.");
      if (!note.canEdit)
        return problem(403, "notes.not_author", "Só quem escreveu a nota pode alterá-la ou apagá-la.");
      state.notes = state.notes.filter((candidate) => candidate !== note);
      return noContent();
    }),
  ];
}
