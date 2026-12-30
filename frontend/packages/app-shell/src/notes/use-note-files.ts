import { useQuery } from "@tanstack/react-query";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { rejectReason } from "@foundation/app-shell/files/model";
import { putFile } from "@foundation/app-shell/files/upload-transport";
import { useFileUploads, type UploadStatus } from "@foundation/app-shell/files/use-file-uploads";
import { notifyFailure } from "@foundation/app-shell/lib/notify";
import {
  noteFileUrl,
  noteUploadPolicyOptions,
  startNoteUpload,
  useNotesSource,
} from "@foundation/app-shell/notes/api";
import type { NoteFileItem } from "@foundation/app-shell/notes/types";

/** Quantos arquivos uma nota leva (o mesmo limite da API). */
export const MAX_NOTE_FILES = 10;

/** Um arquivo no campo da nota: subindo, pronto (já no storage, à espera da nota) ou com erro. */
export type NoteFile = {
  /** Chave estável na tela. */
  key: string;
  file: File;
  status: UploadStatus | "ready";
  /** De 0 a 100, enquanto sobe. */
  progress: number;
  error?: string;
  /** A miniatura, para imagem: local (o que acabou de entrar) ou do servidor (o que a nota já tinha). */
  previewUrl?: string;
  /** O tamanho, quando o arquivo veio do servidor (aí `file` é só um nome). */
  size?: number;
  /** O id na API, quando já chegou. */
  fileId?: string;
};

type Entry = { key: string; file: File; previewUrl?: string };

let nextKey = 0;

/** Um arquivo que a nota já tinha (na edição): pronto, com a miniatura vinda do servidor. */
function kept(api: string, noteId: string, file: NoteFileItem): NoteFile {
  return {
    key: file.id,
    file: new File([], file.fileName, { type: file.contentType }),
    size: file.size,
    status: "ready",
    progress: 100,
    fileId: file.id,
    previewUrl: file.contentType.startsWith("image/") ? noteFileUrl(noteId, file.id, true, api) : undefined,
  };
}

/**
 * Os arquivos de uma nota sendo escrita (ou editada: `initial` são os que ela já tem). Cada um começa
 * a subir assim que entra (colado, solto ou escolhido), direto ao storage; a nota, ao ser salva, leva
 * só os ids dos que chegaram. Tirar um que ainda sobe cancela o envio.
 */
export function useNoteFiles(target: string, initial?: { noteId: string; files: readonly NoteFileItem[] }) {
  const initialFiles = initial?.files ?? [];
  const source = useNotesSource();
  // Sem envio pela fonte (notas de outro app), não há política: o "Anexar" fica fora e nada sobe.
  const policy = useQuery({ ...noteUploadPolicyOptions, enabled: source.uploads });
  const [existing, setExisting] = useState<NoteFile[]>(() =>
    initialFiles.map((file) => kept(source.api, initial!.noteId, file)),
  );
  const existingRef = useRef(existing);
  useEffect(() => {
    existingRef.current = existing;
  });
  const [entries, setEntries] = useState<Entry[]>([]);
  const [ready, setReady] = useState<ReadonlyMap<File, string>>(new Map());
  const entriesRef = useRef(entries);
  useEffect(() => {
    entriesRef.current = entries;
  });

  const reject = useCallback(
    (file: File) => (policy.data ? rejectReason(file, policy.data) : null),
    [policy.data],
  );

  // Só pedir o link e mandar os bytes: quem confirma é a nota, ao ser salva.
  const uploads = useFileUploads(async (file, { signal, onProgress, onSent }) => {
    const started = await startNoteUpload(target, file, signal);
    await putFile(started.upload, file, { signal, onProgress });
    onSent();
    setReady((current) => new Map(current).set(file, started.fileId));
  }, reject);

  // As miniaturas são endereços locais: soltar a memória quando o arquivo sai ou a tela fecha.
  useEffect(
    () => () => {
      for (const entry of entriesRef.current) if (entry.previewUrl) URL.revokeObjectURL(entry.previewUrl);
    },
    [],
  );

  const add = useCallback(
    (incoming: readonly File[]) => {
      if (!source.uploads) return;
      const room = MAX_NOTE_FILES - entriesRef.current.length - existingRef.current.length;
      if (incoming.length > room) {
        notifyFailure(`Uma nota leva até ${MAX_NOTE_FILES} arquivos.`);
      }
      const accepted = incoming.slice(0, Math.max(0, room));
      if (accepted.length === 0) return;

      setEntries((current) => [
        ...current,
        ...accepted.map((file) => ({
          key: `note-file-${++nextKey}`,
          file,
          previewUrl: file.type.startsWith("image/") ? URL.createObjectURL(file) : undefined,
        })),
      ]);
      uploads.add(accepted);
    },
    [uploads, source.uploads],
  );

  const forget = useCallback((entry: Entry) => {
    if (entry.previewUrl) URL.revokeObjectURL(entry.previewUrl);
    setReady((current) => {
      if (!current.has(entry.file)) return current;
      const next = new Map(current);
      next.delete(entry.file);
      return next;
    });
  }, []);

  const uploaded = useMemo<NoteFile[]>(
    () =>
      entries.flatMap((entry): NoteFile[] => {
        const fileId = ready.get(entry.file);
        if (fileId) return [{ ...entry, status: "ready" as const, progress: 100, fileId }];
        const upload = uploads.items.find((item) => item.file === entry.file);
        // Nem na fila nem pronto: foi cancelado.
        if (!upload) return [];
        return [{ ...entry, status: upload.status, progress: upload.progress, error: upload.error }];
      }),
    [entries, ready, uploads.items],
  );
  const files = useMemo(() => [...existing, ...uploaded], [existing, uploaded]);

  const remove = useCallback(
    (key: string) => {
      if (existingRef.current.some((file) => file.key === key)) {
        setExisting((current) => current.filter((file) => file.key !== key));
        return;
      }
      const entry = entriesRef.current.find((candidate) => candidate.key === key);
      if (!entry) return;
      const upload = uploads.items.find((item) => item.file === entry.file);
      if (upload) uploads.dismiss(upload.id);
      forget(entry);
      setEntries((current) => current.filter((candidate) => candidate.key !== key));
    },
    [uploads, forget],
  );

  const retry = useCallback(
    (key: string) => {
      const entry = entriesRef.current.find((candidate) => candidate.key === key);
      const upload = entry && uploads.items.find((item) => item.file === entry.file);
      if (upload) uploads.retry(upload.id);
    },
    [uploads],
  );

  /** A nota foi salva: os arquivos já são dela. */
  const clear = useCallback(() => {
    for (const entry of entriesRef.current) forget(entry);
    setEntries([]);
    setExisting([]);
  }, [forget]);

  return {
    files,
    add,
    remove,
    retry,
    clear,
    /** O que a nota leva ao ser salva, na ordem em que entraram. */
    fileIds: files.flatMap((file) => (file.fileId ? [file.fileId] : [])),
    /** Os arquivos mudaram em relação aos que a nota já tinha (na edição). */
    changed: entries.length > 0 || existing.length !== initialFiles.length,
    /** Algum arquivo ainda está subindo: salvar agora deixaria ele para trás. */
    sending: files.some((file) => file.status !== "ready" && file.status !== "error"),
    failed: files.some((file) => file.status === "error"),
    policy: source.uploads ? policy.data : undefined,
    /** Dá para anexar arquivo novo por esta fonte. */
    canUpload: source.uploads,
  };
}
