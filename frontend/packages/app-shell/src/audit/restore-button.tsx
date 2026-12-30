import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Undo2Icon } from "lucide-react";
import { entityLabel, recordLabel } from "@foundation/app-shell/audit/model";
import type { AuditDictionary, AuditEntry } from "@foundation/app-shell/audit/types";
import { apiRequest } from "@foundation/app-shell/http/client";
import { notifyError, notifySuccess } from "@foundation/app-shell/lib/notify";
import { Button } from "@foundation/ui/components/button";

type RestoreButtonProps = { entry: AuditEntry; dictionary: AuditDictionary };

/**
 * Traz de volta o registro excluído desta linha, pela rota da plataforma (0.56 ou mais nova). Só aparece na linha que o
 * servidor diz que volta (`restorable`): ele já conferiu a permissão e que o registro continua excluído.
 */
export function RestoreButton({ entry, dictionary }: RestoreButtonProps) {
  const client = useQueryClient();
  const restore = useMutation({
    mutationFn: () => apiRequest<void>("POST", `/api/v1/audit/${entry.entityType}/${entry.entityId}/restore`),
    onSuccess: async () => {
      notifySuccess(`${recordLabel(entry, dictionary) ?? entityLabel(entry.entityType, dictionary)} voltou.`);
      // O registro volta às telas do app, que a casca não conhece: tudo o que está aberto se atualiza.
      await client.invalidateQueries();
    },
    onError: notifyError,
  });

  return (
    <Button
      variant="outline"
      size="sm"
      className="w-fit"
      disabled={restore.isPending}
      onClick={() => restore.mutate()}
    >
      <Undo2Icon data-icon="inline-start" />
      {restore.isPending ? "Restaurando…" : "Restaurar"}
    </Button>
  );
}
