// O que quem marcou vê de cada menção: se o aviso chegou, se a pessoa viu e se leu. Regra pura, sem
// tela: a nota só desenha o que sai daqui.
import type { MentionReceipt, MentionReceiptStatus, NotePerson } from "@foundation/app-shell/notes/types";
import { REMOVED_PERSON } from "@foundation/app-shell/notes/mentions";

/** O estado de uma pessoa marcada, já com o nome de hoje. */
export type PersonReceipt = MentionReceipt & { name: string };

/** O que o resumo da nota mostra: o texto e qual sinal (relógio, um visto, dois vistos, lido). */
export type ReceiptSummary = { text: string; tone: "pending" | "delivered" | "seen" | "read" };

const STATUS_LABEL: Record<MentionReceiptStatus, string> = {
  Pending: "Avisando…",
  Notified: "Aviso entregue",
  Seen: "Viu o aviso",
  Read: "Leu",
  NotNotified: "Não é mais da equipe",
};

/** Como o estado aparece ao lado do nome, na lista de quem foi marcado. */
export const receiptLabel = (status: MentionReceiptStatus) => STATUS_LABEL[status];

// Na pastilha da lista de menções, depois do nome: curto, e dizendo o que falta ("ainda não viu").
const CHIP_LABEL: Record<MentionReceiptStatus, string> = {
  Pending: "avisando…",
  Notified: "ainda não viu",
  Seen: "viu o aviso",
  Read: "leu",
  NotNotified: "saiu da equipe",
};

/**
 * O estado na pastilha de cada pessoa, na lista de menções: "leu há 2 h", "viu o aviso ontem", "ainda
 * não viu". A hora só vai quando a pessoa fez alguma coisa (viu ou leu).
 */
export function receiptChipLabel(receipt: MentionReceipt, timeAgo: (value: string) => string): string {
  const label = CHIP_LABEL[receipt.status];
  const moment = receipt.status === "Read" || receipt.status === "Seen" ? receiptMoment(receipt) : null;
  return moment ? `${label} ${timeAgo(moment)}` : label;
}

/** Cada pessoa marcada com o estado dela, na ordem em que a nota as mostra. */
export function withNames(
  receipts: readonly MentionReceipt[],
  mentions: readonly NotePerson[],
): PersonReceipt[] {
  const names = new Map(mentions.map((person) => [person.id.toLowerCase(), person.name]));
  return receipts.map((receipt) => ({
    ...receipt,
    name: names.get(receipt.userId.toLowerCase()) ?? REMOVED_PERSON,
  }));
}

/** O momento que importa para o estado (quando leu, quando viu, quando chegou). */
export function receiptMoment(receipt: MentionReceipt): string | null {
  switch (receipt.status) {
    case "Read":
      return receipt.readAt;
    case "Seen":
      return receipt.seenAt;
    case "Notified":
      return receipt.notifiedAt;
    default:
      return null;
  }
}

/**
 * O resumo numa linha, ao pé da nota. Uma pessoa: o que aconteceu com ela ("Ana leu"). Várias: o
 * passo mais adiantado que alguém deu, contado ("Lida por 2 de 3"), até todas lerem ("Lida por todos").
 * Quem saiu da equipe sem ler não conta no total: não vai mais ler.
 */
export function receiptSummary(receipts: readonly PersonReceipt[]): ReceiptSummary | null {
  if (receipts.length === 0) return null;

  if (receipts.length === 1) {
    const [only] = receipts as [PersonReceipt];
    switch (only.status) {
      case "Read":
        return { text: `${only.name} leu`, tone: "read" };
      case "Seen":
        return { text: `${only.name} viu o aviso`, tone: "seen" };
      case "Notified":
        return { text: `Aviso entregue a ${only.name}`, tone: "delivered" };
      case "NotNotified":
        return { text: `${only.name} não é mais da equipe`, tone: "delivered" };
      default:
        return { text: `Avisando ${only.name}…`, tone: "pending" };
    }
  }

  const reachable = receipts.filter((receipt) => receipt.status !== "NotNotified");
  const total = reachable.length;
  const count = (...statuses: MentionReceiptStatus[]) =>
    reachable.filter((receipt) => statuses.includes(receipt.status)).length;

  const read = count("Read");
  if (total > 0 && read === total) return { text: "Lida por todos", tone: "read" };
  if (read > 0) return { text: `Lida por ${read} de ${total}`, tone: "seen" };

  const seen = count("Seen");
  if (seen > 0) return { text: `Vista por ${seen} de ${total}`, tone: "seen" };

  const delivered = count("Notified");
  if (total > 0 && delivered === total) return { text: "Aviso entregue a todos", tone: "delivered" };
  if (delivered > 0) return { text: `Aviso entregue a ${delivered} de ${total}`, tone: "delivered" };
  return total > 0
    ? { text: "Avisando…", tone: "pending" }
    : { text: "Ninguém marcado está mais na equipe", tone: "delivered" };
}
