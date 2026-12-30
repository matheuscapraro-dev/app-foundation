import { HistoryIcon } from "lucide-react";
import { lazy, Suspense, useState } from "react";
import type { AuditDictionary, AuditTarget } from "@foundation/app-shell/audit/types";
import { useCan } from "@foundation/app-shell/identity/session";
import { Button } from "@foundation/ui/components/button";
import { Tooltip, TooltipContent, TooltipTrigger } from "@foundation/ui/components/tooltip";

// A gaveta só é baixada quando alguém abre: quase ninguém abre, e o botão está em todo registro.
const AuditPanel = lazy(() =>
  import("@foundation/app-shell/audit/audit-panel").then((module) => ({ default: module.AuditPanel })),
);

type AuditButtonProps = {
  target: AuditTarget;
  /** A permissão de leitura da auditoria no app (a mesma de `Audit.ReadPermission` no backend). */
  permission: string;
  recordName?: string;
  dictionary?: AuditDictionary;
  className?: string;
};

/**
 * O botão discreto de auditoria de um registro: um ícone sem destaque, que abre a gaveta com quem
 * mudou, quando e o quê. Quem não tem a permissão não vê o botão.
 */
export function AuditButton({ target, permission, recordName, dictionary, className }: AuditButtonProps) {
  const allowed = useCan(permission);
  const [open, setOpen] = useState(false);
  // Depois de aberta uma vez, a gaveta fica montada para fechar com a animação.
  const [mounted, setMounted] = useState(false);

  if (!allowed) {
    return null;
  }

  return (
    <>
      <Tooltip>
        <TooltipTrigger
          render={
            <Button
              variant="ghost"
              size="icon-sm"
              className={className ?? "text-muted-foreground"}
              aria-label="Auditoria"
              onClick={() => {
                setMounted(true);
                setOpen(true);
              }}
            />
          }
        >
          <HistoryIcon />
        </TooltipTrigger>
        <TooltipContent>Auditoria: quem mudou, quando e o quê</TooltipContent>
      </Tooltip>
      {mounted ? (
        <Suspense fallback={null}>
          <AuditPanel
            open={open}
            onOpenChange={setOpen}
            target={target}
            recordName={recordName}
            dictionary={dictionary}
          />
        </Suspense>
      ) : null}
    </>
  );
}
