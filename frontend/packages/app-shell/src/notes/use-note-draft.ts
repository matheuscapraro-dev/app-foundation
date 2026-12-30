import { useQuery } from "@tanstack/react-query";
import { useEffect, useMemo, useState } from "react";
import type { MentionPerson } from "@foundation/ui/lib/mentions";
import { useMe } from "@foundation/app-shell/identity/session";
import { mentionableOptionsAt, useNotesSource } from "@foundation/app-shell/notes/api";
import { toDraftText, toNoteBody } from "./mentions";

type StoredDraft = { text: string; mentioned: MentionPerson[] };

const DRAFT_PREFIX = "foundation.note-draft.";

function readDraft(key: string | undefined): StoredDraft | null {
  if (!key) return null;
  try {
    const parsed = JSON.parse(localStorage.getItem(DRAFT_PREFIX + key) ?? "null") as StoredDraft | null;
    return parsed && typeof parsed.text === "string" && Array.isArray(parsed.mentioned) ? parsed : null;
  } catch {
    return null;
  }
}

function writeDraft(key: string, draft: StoredDraft | null) {
  try {
    if (draft && draft.text.trim()) localStorage.setItem(DRAFT_PREFIX + key, JSON.stringify(draft));
    else localStorage.removeItem(DRAFT_PREFIX + key);
  } catch {
    // Sem localStorage (modo privado restrito): o rascunho vale só enquanto a página está aberta.
  }
}

/**
 * O rascunho de uma nota com menções: o texto como a pessoa vê ("@Nome"), quem pode ser marcado (a
 * equipe, menos quem escreve, que não se avisa sozinho) e quem já foi marcado, para o texto voltar
 * ao formato da API (`<@id>`) na hora de salvar.
 *
 * Com `persistKey`, o texto fica guardado neste aparelho enquanto não é salvo: sair do registro e voltar
 * (ou recarregar a página) não perde o que a pessoa estava escrevendo.
 */
export function useNoteDraft(
  initialBody = "",
  initialMentions: readonly MentionPerson[] = [],
  persistKey?: string,
) {
  const me = useMe();
  const { api } = useNotesSource();
  const team = useQuery(mentionableOptionsAt(api));
  const [stored] = useState(() => readDraft(persistKey));
  const [text, setText] = useState(() => stored?.text ?? toDraftText(initialBody, initialMentions));
  const [mentioned, setMentioned] = useState<MentionPerson[]>(
    () => stored?.mentioned ?? [...initialMentions],
  );

  useEffect(() => {
    if (!persistKey) return;
    const timer = setTimeout(() => writeDraft(persistKey, { text, mentioned }), 400);
    return () => clearTimeout(timer);
  }, [persistKey, text, mentioned]);

  const people = useMemo(() => (team.data ?? []).filter((person) => person.id !== me.id), [team.data, me.id]);

  return {
    text,
    setText,
    people,
    /** A equipe já carregou e não há mais ninguém além de quem escreve: o "@" explica em vez de sugerir. */
    alone: team.isSuccess && people.length === 0,
    /** Alguém foi escolhido na lista: o "@Nome" dele passa a valer como menção. */
    addMention: (person: MentionPerson) =>
      setMentioned((current) =>
        current.some((known) => known.id === person.id) ? current : [...current, person],
      ),
    /** O texto no formato da API, sem espaços nas pontas. */
    body: () => toNoteBody(text.trim(), mentioned),
    reset: () => {
      setText("");
      setMentioned([]);
      if (persistKey) writeDraft(persistKey, null);
    },
    /** Veio um rascunho guardado de outra visita: a tela pode dizer isso. */
    restored: Boolean(stored?.text.trim()),
  };
}
