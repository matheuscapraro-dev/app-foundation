// Os contratos das notas da plataforma (Foundation.Notes, rotas em /api/v1/notes).

/** Uma pessoa numa nota: quem escreveu ou quem foi marcado, com o nome de hoje. */
export type NotePerson = { id: string; name: string };

/** Um arquivo anexado a uma nota. `inline`: a tela pode mostrar (imagem, PDF) em vez de só baixar. */
export type NoteFileItem = {
  id: string;
  fileName: string;
  contentType: string;
  size: number;
  inline: boolean;
};

export type MentionReceiptStatus = "Pending" | "Notified" | "Seen" | "Read" | "NotNotified";

/** Em que pé está o aviso de uma pessoa marcada (só quem escreveu recebe). */
export type MentionReceipt = {
  userId: string;
  status: MentionReceiptStatus;
  notifiedAt: string | null;
  seenAt: string | null;
  readAt: string | null;
  emailedAt: string | null;
};

export type NoteItem = {
  id: string;
  target: string;
  /** O texto com as menções no formato `<@id>`; os nomes vêm em `mentioned`. */
  body: string;
  pinned: boolean;
  /** Nulo quando a conta de quem escreveu foi apagada. */
  author: NotePerson | null;
  createdAt: string;
  editedAt: string | null;
  mentioned: NotePerson[];
  files: NoteFileItem[];
  /** Só para quem escreveu: o aviso de cada pessoa marcada, na ordem do texto. */
  receipts: MentionReceipt[] | null;
  /** Quem vê foi marcado e ainda não leu o aviso. */
  mentionsYouUnread: boolean;
  /** Quem vê escreveu a nota: corrige e apaga. */
  canEdit: boolean;
};

/** As notas de um alvo e se quem vê pode escrever nele. */
export type NotesList = { items: NoteItem[]; canWrite: boolean };

/** Quem pode ser marcado (membro ativo da empresa). */
export type MentionablePerson = { id: string; name: string; email: string };
