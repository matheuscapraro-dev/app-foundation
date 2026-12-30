import { AuditButton } from "@foundation/app-shell/audit/audit-button";
import { Permission } from "@/features/session/model";
import { auditDictionary } from "./dictionary";
import type { AuditRecordType } from "./model";

export type RecordAuditProps = {
  type: AuditRecordType;
  id: string;
  /** O nome do registro, no topo da gaveta. */
  name: string;
};

const dictionary = auditDictionary();

/** O botão de auditoria com o dicionário do app. Vem sob demanda (ver `record-audit.tsx`). */
export function RecordAuditPanel({ type, id, name }: RecordAuditProps) {
  return (
    <AuditButton
      target={{ entityType: type, entityId: id }}
      permission={Permission.AuditRead}
      recordName={name}
      dictionary={dictionary}
    />
  );
}
