import { Dialog as DialogPrimitive } from "@base-ui/react/dialog";
import { useState } from "react";
import { ConfirmDialog } from "@foundation/ui/composed/confirm-dialog";
import { PdfEditorBody, type PdfEditorProps } from "@foundation/ui/composed/pdf-editor-body";
import type { PdfReadyNote } from "@foundation/ui/composed/pdf-editor-panel";
import { isHandledEscape } from "@foundation/ui/lib/handled-escape";
import { dialogMotion, overlayMotion } from "@foundation/ui/lib/motion";
import type { PdfEdit } from "@foundation/ui/lib/pdf-edit";
import { cn } from "@foundation/ui/lib/utils";

export type { PdfEdit, PdfEditorProps, PdfReadyNote };

/**
 * Edita um PDF dentro do app: notas, texto trocado, áreas apagadas, tolerância, rugosidade, medida crítica, setas e
 * destaques, com desfazer. Ao salvar, monta o arquivo novo no navegador e entrega ao app, que decide onde guardar.
 *
 * O que foi apagado ou trocado sai mesmo do arquivo (a página vira imagem), não fica por baixo de um retângulo branco.
 *
 * É pesado: no app, carregue sob demanda (`lazyOverlay`). Precisa do plugin `pdfViewerAssets`, como o `PdfViewer`.
 */
export function PdfEditor(props: PdfEditorProps) {
  const { open, onOpenChange, name } = props;
  const [dirty, setDirty] = useState(false);
  const [saving, setSaving] = useState(false);
  const [leaving, setLeaving] = useState(false);

  const close = () => {
    setDirty(false);
    setLeaving(false);
    onOpenChange(false);
  };
  const ask = () => {
    if (saving) return;
    if (dirty) setLeaving(true);
    else close();
  };

  return (
    <DialogPrimitive.Root
      open={open}
      onOpenChange={(next, details) => {
        if (next || isHandledEscape(details.event)) return;
        // Clicar fora não joga o trabalho fora.
        if (details.reason === "outside-press") return;
        ask();
      }}
    >
      <DialogPrimitive.Portal>
        <DialogPrimitive.Backdrop className={cn("fixed inset-0 z-50 bg-black/60", overlayMotion)} />
        <DialogPrimitive.Popup
          // Aberto por cima de outra janela (a da peça), a seta não pode trocar o item de baixo e levar o trabalho junto.
          onKeyDown={(event) => {
            if (event.key.startsWith("Arrow")) event.stopPropagation();
          }}
          className={cn(
            "fixed inset-0 z-50 flex flex-col overflow-hidden bg-background text-foreground shadow-xl outline-none sm:inset-3 sm:rounded-xl sm:ring-1 sm:ring-foreground/10",
            dialogMotion,
          )}
        >
          <DialogPrimitive.Title className="sr-only">Editar {name}</DialogPrimitive.Title>
          <PdfEditorBody
            {...props}
            key={props.src}
            saving={saving}
            onSaving={setSaving}
            onDirty={setDirty}
            onAskClose={ask}
            onDone={close}
          />
          <ConfirmDialog
            open={leaving}
            onOpenChange={setLeaving}
            title="Sair sem salvar?"
            description="As mudanças feitas neste PDF desde a última vez que você salvou serão perdidas."
            confirmLabel="Sair sem salvar"
            onConfirm={close}
            destructive
          />
        </DialogPrimitive.Popup>
      </DialogPrimitive.Portal>
    </DialogPrimitive.Root>
  );
}
