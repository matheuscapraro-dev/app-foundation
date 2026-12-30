import { AuditLog } from "@foundation/app-shell/audit/audit-log";
import { Card, CardContent } from "@foundation/ui/components/card";
import { Page, PageHeader } from "@foundation/ui/composed/page";
import { auditDictionary } from "../dictionary";

const dictionary = auditDictionary();

/**
 * A auditoria geral: tudo o que mudou na empresa, de qualquer registro. O que foi excluído e tem volta (uma nota)
 * traz o botão de restaurar na própria linha.
 */
export function AuditScreen() {
  return (
    <Page className="max-w-4xl">
      <PageHeader
        title="Auditoria"
        description="Tudo o que mudou na empresa: quem, quando e o quê. Busque pelo nome, filtre por pessoa, tipo ou período."
      />
      <Card>
        <CardContent>
          <AuditLog dictionary={dictionary} />
        </CardContent>
      </Card>
    </Page>
  );
}
