import { detailViews } from "@foundation/app-shell/audit/model";
import type { AuditDictionary, AuditEntry } from "@foundation/app-shell/audit/types";

/** O motivo que a pessoa deu e o que a ação guardou (quantos itens, para quem). Sem nada disso, some. */
export function AuditActionNotes({ entry, dictionary }: { entry: AuditEntry; dictionary: AuditDictionary }) {
  const details = detailViews(entry, dictionary);
  return (
    <>
      {entry.reason ? <p className="text-sm text-muted-foreground">Motivo: {entry.reason}</p> : null}
      {details.length > 0 ? (
        <dl className="flex min-w-0 flex-wrap gap-x-4 gap-y-1 text-sm">
          {details.map((detail) => (
            <div key={detail.name} className="flex min-w-0 gap-1.5">
              <dt className="shrink-0 text-muted-foreground">{detail.name}</dt>
              <dd className="min-w-0 wrap-anywhere">{detail.text}</dd>
            </div>
          ))}
        </dl>
      ) : null}
    </>
  );
}
