import type { ReactNode } from "react";
import { Button } from "@foundation/ui/components/button";
import { Spinner } from "@foundation/ui/components/spinner";
import {
  ResponsiveDialog,
  ResponsiveDialogClose,
  ResponsiveDialogFooter,
} from "@foundation/ui/composed/responsive-dialog";

type ConfirmDialogProps = {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  /** O que acontece, em uma ou duas frases: o que some e o que fica. */
  description: ReactNode;
  /** O verbo da ação ("Apagar", "Remover"), nunca "OK". */
  confirmLabel: string;
  onConfirm: () => void;
  /** A ação está em andamento: trava os botões e mostra progresso. */
  pending?: boolean;
  /** Ação que não tem volta: o botão ganha a cor de perigo. */
  destructive?: boolean;
};

/**
 * Pede confirmação antes de uma ação que não se desfaz. Quem chama fecha o diálogo quando a ação
 * termina (no sucesso da mutação), para um erro não sumir junto com ele.
 */
export function ConfirmDialog({
  open,
  onOpenChange,
  title,
  description,
  confirmLabel,
  onConfirm,
  pending = false,
  destructive = false,
}: ConfirmDialogProps) {
  return (
    <ResponsiveDialog open={open} onOpenChange={onOpenChange} title={title}>
      <div className="grid gap-4">
        <div className="text-sm text-muted-foreground">{description}</div>
        <ResponsiveDialogFooter>
          <ResponsiveDialogClose disabled={pending}>Cancelar</ResponsiveDialogClose>
          <Button
            variant={destructive ? "destructive" : "default"}
            disabled={pending}
            aria-busy={pending}
            onClick={onConfirm}
          >
            {pending ? <Spinner data-icon="inline-start" /> : null}
            {confirmLabel}
          </Button>
        </ResponsiveDialogFooter>
      </div>
    </ResponsiveDialog>
  );
}
