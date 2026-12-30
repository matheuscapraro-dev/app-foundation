import { HistoryIcon } from "lucide-react";
import { Button } from "@foundation/ui/components/button";
import { draftAge } from "@foundation/ui/lib/form-draft";
import { cn } from "@foundation/ui/lib/utils";

type DraftNoticeProps = {
  /** Quando o rascunho foi guardado; sem ele, o aviso não aparece. */
  savedAt: Date | undefined;
  onResume: () => void;
  onDiscard: () => void;
  className?: string;
};

/**
 * O aviso de que ficou um rascunho de outra visita neste formulário (ver `useFormDraft`): a pessoa
 * escolhe retomar de onde parou ou descartar. Nada é trocado na tela sem ela pedir, porque o registro
 * pode ter mudado desde então.
 */
export function DraftNotice({ savedAt, onResume, onDiscard, className }: DraftNoticeProps) {
  if (!savedAt) return null;
  return (
    <div
      role="status"
      data-slot="draft-notice"
      className={cn(
        "flex flex-wrap items-center gap-x-3 gap-y-2 rounded-lg border-info/40 surface bg-info/10 px-3 py-2 text-sm",
        className,
      )}
    >
      <HistoryIcon aria-hidden className="size-4 shrink-0 text-muted-foreground" />
      <p className="min-w-0 flex-1">
        Você deixou um rascunho aqui <span className="text-muted-foreground">({draftAge(savedAt)})</span>.
      </p>
      <div className="flex gap-2">
        <Button type="button" size="sm" variant="ghost" onClick={onDiscard}>
          Descartar
        </Button>
        <Button type="button" size="sm" onClick={onResume}>
          Retomar
        </Button>
      </div>
    </div>
  );
}
