import { DownloadIcon } from "lucide-react";
import { useState } from "react";
import { Button } from "@foundation/ui/components/button";
import { Hint } from "@foundation/ui/composed/hint";
import { lazyOverlay } from "@foundation/app-shell/components/lazy-overlay";
import { notifyError } from "@foundation/app-shell/lib/notify";
import type { ExportDialogProps } from "./export-dialog";
import type { SheetExport } from "./sheet";

const ExportDialog = lazyOverlay<ExportDialogProps>(() =>
  import("./export-dialog").then((module) => module.ExportDialog),
);

type ExportButtonProps<T> = {
  /**
   * Monta a descrição do download, com os filtros do momento do clique. Em geral um `import()` do
   * `export.ts` da feature, que assim só é baixado quando alguém abre a janela.
   */
  load: () => Promise<SheetExport<T>>;
  /** O que se baixa, no plural ("contas"), para o título e os avisos. */
  items: string;
  /** Só o ícone, com o texto na dica (no cabeçalho da tela, onde o espaço é curto). */
  iconOnly?: boolean;
};

/** O botão que abre a janela de download de uma lista (o que entra, em que formato, com que colunas). */
export function ExportButton<T>({ load, items, iconOnly = false }: ExportButtonProps<T>) {
  const [sheet, setSheet] = useState<SheetExport<unknown> | null>(null);
  const [open, setOpen] = useState(false);
  const [loading, setLoading] = useState(false);

  const start = async () => {
    setLoading(true);
    try {
      // A janela só leva as linhas das fontes às colunas, sem olhar para dentro delas.
      setSheet((await load()) as SheetExport<unknown>);
      setOpen(true);
    } catch (error) {
      notifyError(error);
    } finally {
      setLoading(false);
    }
  };

  const label = `Baixar ${items}`;
  const button = (
    <Button
      variant="outline"
      size={iconOnly ? "icon" : "sm"}
      onClick={() => void start()}
      onPointerEnter={ExportDialog.preload}
      onFocus={ExportDialog.preload}
      disabled={loading}
      aria-busy={loading}
      aria-haspopup="dialog"
      aria-label={label}
    >
      <DownloadIcon data-icon={iconOnly ? undefined : "inline-start"} />
      {iconOnly ? null : "Baixar"}
    </Button>
  );

  return (
    <>
      {iconOnly ? <Hint label={label}>{button}</Hint> : button}
      {sheet ? <ExportDialog open={open} onOpenChange={setOpen} sheet={sheet} items={items} /> : null}
    </>
  );
}
