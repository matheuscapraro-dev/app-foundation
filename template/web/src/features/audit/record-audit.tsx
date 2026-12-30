import { lazy, Suspense } from "react";
import { useCan } from "@foundation/app-shell/identity/session";
import { Permission } from "@/features/session/model";
import type { RecordAuditProps } from "./record-audit-panel";

// O botão, a gaveta e o dicionário só são baixados por quem pode ver a auditoria: quem não
// pode não recebe nada, e a lista não fica mais pesada para essa pessoa.
const RecordAuditPanel = lazy(() =>
  import("./record-audit-panel").then((module) => ({ default: module.RecordAuditPanel })),
);

/**
 * O botão discreto de auditoria de um registro (quem mudou, quando e o quê), ao lado das ações. Só
 * aparece para quem tem a permissão.
 */
export function RecordAudit(props: RecordAuditProps) {
  if (!useCan(Permission.AuditRead)) {
    return null;
  }

  return (
    <Suspense fallback={null}>
      <RecordAuditPanel {...props} />
    </Suspense>
  );
}
