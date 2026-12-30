// As regras puras do sino e da central: o número, o que ele diz ao leitor de tela, há quanto tempo e os
// textos de lista vazia. A tela só desenha o que sai daqui.
import { formatDate } from "@foundation/app-shell/lib/dates";

/** O número no sino: nada sem avisos novos, e "99+" quando passa disso. */
export function unreadBadge(count: number): string | null {
  if (count <= 0) return null;
  return count > 99 ? "99+" : String(count);
}

/** O nome do botão para o leitor de tela, com quantos avisos novos há. */
export function bellLabel(count: number): string {
  if (count <= 0) return "Avisos";
  return count === 1 ? "Avisos, 1 não lido" : `Avisos, ${count > 99 ? "mais de 99" : count} não lidos`;
}

/** "Menções, 3 não lidos": o nome da pílula para o leitor de tela. */
export function topicAccessibleLabel(label: string, count: number): string {
  if (count <= 0) return label;
  return count === 1 ? `${label}, 1 não lido` : `${label}, ${count > 99 ? "mais de 99" : count} não lidos`;
}

const MINUTE = 60_000;
const HOUR = 60 * MINUTE;
const dayMonth = new Intl.DateTimeFormat("pt-BR", { day: "numeric", month: "short" });

/** Há quanto tempo, curto: "agora", "há 5 min", "há 3 h", "ontem" e, depois, a data. */
export function timeAgo(value: string, now: Date = new Date()): string {
  const at = new Date(value);
  const elapsed = now.getTime() - at.getTime();
  if (elapsed < MINUTE) return "agora";
  if (elapsed < HOUR) return `há ${Math.floor(elapsed / MINUTE)} min`;

  const startOfToday = new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime();
  if (at.getTime() >= startOfToday) return `há ${Math.floor(elapsed / HOUR)} h`;
  if (at.getTime() >= startOfToday - 24 * HOUR) return "ontem";
  return at.getFullYear() === now.getFullYear() ? dayMonth.format(at) : formatDate(at);
}

export type CenterStatus = "all" | "unread" | "archived";

/** O que dizer quando o filtro da central não tem nada. */
export function emptyCenterText(
  status: CenterStatus,
  topicLabel: string | undefined,
  emptyDescription: string,
): { title: string; description: string } {
  const where = topicLabel ? ` em ${topicLabel.toLowerCase()}` : "";
  switch (status) {
    case "unread":
      return {
        title: "Tudo lido",
        description: `Nenhum aviso novo${where}. Quando chegar, aparece aqui na hora.`,
      };
    case "archived":
      return {
        title: "Nada arquivado",
        description:
          "Arquive o que já resolveu para deixar a lista limpa: o aviso continua aqui, se precisar.",
      };
    default:
      return topicLabel
        ? { title: "Nada por aqui", description: `Ainda não houve aviso${where}.` }
        : { title: "Nenhum aviso ainda", description: emptyDescription };
  }
}
