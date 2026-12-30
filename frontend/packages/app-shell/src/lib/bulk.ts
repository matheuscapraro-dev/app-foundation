// O resultado de uma ação em lote (Foundation.Application.Bulk): quantos mudaram e os que ficaram de
// fora, com o motivo. O aviso é o mesmo em todos os apps.
import { notifySuccess, notifyWarning } from "@foundation/app-shell/lib/notify";

export type BulkSkipped = { id: string; title: string; reason: string };
export type BulkResult = { changed: number; skipped: readonly BulkSkipped[] };

/** Quantos motivos cabem num aviso antes de virar "e mais N". */
const MAX_REASONS = 3;

/** A frase do resultado: "3 cotações mudaram; 1 ficou de fora. ORC-0012: já foi enviada." */
export function bulkMessage(result: BulkResult, noun: { one: string; many: string }): string {
  const { changed, skipped } = result;
  const done =
    changed === 0
      ? `Nada mudou em ${noun.many}`
      : changed === 1
        ? `1 ${noun.one} mudou`
        : `${changed} ${noun.many} mudaram`;
  if (skipped.length === 0) {
    return `${done}.`;
  }

  const out = skipped.length === 1 ? "1 ficou de fora" : `${skipped.length} ficaram de fora`;
  const reasons = skipped.slice(0, MAX_REASONS).map((skip) => `${skip.title}: ${skip.reason}`);
  const more = skipped.length - reasons.length;
  return `${done}; ${out}. ${reasons.join(" ")}${more > 0 ? ` E mais ${more}.` : ""}`;
}

/** Conta à pessoa o que a ação em lote fez; com algo de fora, em tom de atenção. */
export function notifyBulkResult(result: BulkResult, noun: { one: string; many: string }): void {
  const message = bulkMessage(result, noun);
  if (result.skipped.length === 0) {
    notifySuccess(message);
  } else {
    notifyWarning(message);
  }
}
