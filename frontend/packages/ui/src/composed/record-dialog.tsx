import { Dialog as DialogPrimitive } from "@base-ui/react/dialog";
import { ChevronDownIcon, ChevronUpIcon, XIcon } from "lucide-react";
import { useRef, type KeyboardEvent, type ReactNode, type Ref } from "react";
import { Button } from "@foundation/ui/components/button";
import { DialogOverlay, DialogPortal } from "@foundation/ui/components/dialog";
import { useDiscardGuard } from "@foundation/ui/composed/discard-guard";
import { Drawer, DrawerClose, DrawerContent, DrawerTitle } from "@foundation/ui/components/drawer";
import { useIsMobile } from "@foundation/ui/hooks/use-mobile";
import type { RecordPager } from "@foundation/ui/hooks/use-record-pager";
import { dialogMotion } from "@foundation/ui/lib/motion";
import { cn } from "@foundation/ui/lib/utils";

// A janela grande de um registro (ver record.tsx): o conteúdo é o mesmo da página própria.

type RecordDialogProps = {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** O nome do registro, que leitores de tela anunciam ao abrir. */
  title: string;
  /** Onde a pessoa está (ex.: "Contas"), no canto esquerdo da barra. */
  context?: ReactNode;
  /** Ações da barra, antes do fechar (ex.: abrir em tela cheia). */
  toolbar?: ReactNode;
  /**
   * O anterior e o próximo da lista de onde o registro foi aberto (`useRecordPager`): dois botões na barra
   * e, no teclado, Alt + seta para cima ou para baixo.
   */
  pager?: RecordPager;
  /** Pergunta antes de fechar sem querer com um formulário alterado (padrão). `false` desliga. */
  confirmDiscard?: boolean;
  children: ReactNode;
};

/**
 * O registro aberto por cima da lista, quase do tamanho da tela, sem perder o lugar de onde veio
 * (como um item de trabalho no Azure DevOps). A barra do topo fica parada com o contexto, as ações
 * e o fechar; o conteúdo rola por dentro. No celular ocupa a tela inteira, subindo de baixo.
 */
export function RecordDialog({
  open,
  onOpenChange,
  title,
  context,
  toolbar,
  pager,
  confirmDiscard = true,
  children,
}: RecordDialogProps) {
  const isMobile = useIsMobile();
  const guard = useDiscardGuard(open, onOpenChange, confirmDiscard);
  // Ao abrir, o foco vai para o conteúdo (não para o primeiro botão da barra): quem usa teclado
  // começa a ler o registro, e o Tab segue pelas ações dele.
  const contentRef = useRef<HTMLDivElement>(null);

  const goTo = (go: () => void) =>
    guard.leave(() => {
      // O registro novo começa do topo, não de onde a pessoa parou no anterior.
      if (contentRef.current) contentRef.current.scrollTop = 0;
      go();
    });
  const pagerButtons = pager ? <PagerButtons pager={pager} goTo={goTo} /> : null;
  const onKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    const go = pagerKey(event, pager);
    if (!go) return;
    event.preventDefault();
    goTo(go);
  };

  if (isMobile) {
    return (
      <Drawer open={open} onOpenChange={guard.onOpenChange}>
        <DrawerContent
          data-slot="record-dialog"
          className="h-[calc(100dvh-max(0.5rem,env(safe-area-inset-top)))] max-h-[calc(100dvh-max(0.5rem,env(safe-area-inset-top)))]"
        >
          <DrawerTitle className="sr-only">{title}</DrawerTitle>
          <RecordBar
            context={context}
            pager={pagerButtons}
            toolbar={toolbar}
            close={
              <DrawerClose
                render={<Button variant="ghost" size="icon-sm" className="text-muted-foreground" />}
              >
                <XIcon />
                <span className="sr-only">Fechar</span>
              </DrawerClose>
            }
          />
          <RecordScroll ref={contentRef} className="p-4 pb-[max(1rem,env(safe-area-inset-bottom))]">
            {guard.wrap(children)}
          </RecordScroll>
        </DrawerContent>
      </Drawer>
    );
  }

  return (
    <DialogPrimitive.Root open={open} onOpenChange={guard.onOpenChange}>
      <DialogPortal>
        <DialogOverlay />
        <DialogPrimitive.Popup
          data-slot="record-dialog"
          initialFocus={contentRef}
          onKeyDown={onKeyDown}
          className={cn(
            "fixed top-1/2 left-1/2 z-50 flex h-[min(60rem,calc(100dvh-3rem))] w-[min(92rem,calc(100vw-3rem))] -translate-x-1/2 -translate-y-1/2 flex-col overflow-hidden rounded-xl bg-background text-sm shadow-xl ring-1 ring-foreground/10 outline-none",
            // Janela grande: cresce menos que um diálogo comum, senão parece que a tela inteira pulsa.
            dialogMotion,
            "data-starting-style:scale-[0.98]",
          )}
        >
          <DialogPrimitive.Title className="sr-only">{title}</DialogPrimitive.Title>
          <RecordBar
            context={context}
            pager={pagerButtons}
            toolbar={toolbar}
            close={
              <DialogPrimitive.Close
                render={<Button variant="ghost" size="icon-sm" className="text-muted-foreground" />}
              >
                <XIcon />
                <span className="sr-only">Fechar</span>
              </DialogPrimitive.Close>
            }
          />
          <RecordScroll ref={contentRef} className="p-6">
            {guard.wrap(children)}
          </RecordScroll>
        </DialogPrimitive.Popup>
      </DialogPortal>
    </DialogPrimitive.Root>
  );
}

/** O que Alt + seta faz, se a tecla veio da própria janela (não de outra aberta por cima) e fora de um campo. */
function pagerKey(event: KeyboardEvent<HTMLElement>, pager: RecordPager | undefined) {
  if (!pager || !event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return undefined;
  if (!(event.target instanceof HTMLElement) || !event.currentTarget.contains(event.target)) return undefined;
  // No campo, Alt + seta é do campo: abre a lista de um seletor, anda no texto.
  if (event.target.closest('input, textarea, select, [contenteditable="true"], [role="combobox"]'))
    return undefined;
  if (event.key === "ArrowUp") return pager.onPrevious;
  if (event.key === "ArrowDown") return pager.onNext;
  return undefined;
}

function PagerButtons({ pager, goTo }: { pager: RecordPager; goTo: (go: () => void) => void }) {
  return (
    <div role="group" aria-label="Andar pela lista" className="flex items-center">
      {pager.position ? (
        <span aria-live="polite" className="mr-1 text-xs whitespace-nowrap tabular-nums">
          {pager.position.current} de {pager.position.total}
        </span>
      ) : null}
      <PagerButton label="Anterior" keys="Alt + ↑" shortcut="Alt+ArrowUp" go={pager.onPrevious} goTo={goTo}>
        <ChevronUpIcon />
      </PagerButton>
      <PagerButton label="Próximo" keys="Alt + ↓" shortcut="Alt+ArrowDown" go={pager.onNext} goTo={goTo}>
        <ChevronDownIcon />
      </PagerButton>
    </div>
  );
}

function PagerButton({
  label,
  keys,
  shortcut,
  go,
  goTo,
  children,
}: {
  label: string;
  /** As teclas como a dica as mostra. */
  keys: string;
  /** As teclas como o leitor de tela as recebe. */
  shortcut: string;
  go: (() => void) | undefined;
  goTo: (go: () => void) => void;
  children: ReactNode;
}) {
  return (
    <Button
      variant="ghost"
      size="icon-sm"
      className="text-muted-foreground"
      title={`${label} (${keys})`}
      aria-label={label}
      aria-keyshortcuts={shortcut}
      disabled={!go}
      // Chegou ao fim da lista: o botão se apaga, mas o foco do teclado fica nele, dentro da janela.
      focusableWhenDisabled
      onClick={() => {
        if (go) goTo(go);
      }}
    >
      {children}
    </Button>
  );
}

function RecordBar({
  context,
  pager,
  toolbar,
  close,
}: {
  context?: ReactNode;
  pager?: ReactNode;
  toolbar?: ReactNode;
  close: ReactNode;
}) {
  return (
    <div
      data-slot="record-bar"
      className="flex min-h-12 shrink-0 items-center justify-between gap-2 border-b px-4 py-1.5 text-sm text-muted-foreground"
    >
      <div className="flex min-w-0 items-center gap-2 truncate">{context}</div>
      <div className="flex shrink-0 items-center gap-1">
        {pager}
        {toolbar}
        {close}
      </div>
    </div>
  );
}

/** A área que rola dentro da janela; as colunas grudadas medem a altura por ela, não pela janela. */
function RecordScroll({
  ref,
  className,
  children,
}: {
  ref?: Ref<HTMLDivElement>;
  className?: string;
  children: ReactNode;
}) {
  return (
    <div
      ref={ref}
      tabIndex={-1}
      data-slot="record-scroll"
      data-scroll-root=""
      // O corpo da janela é chão, como a tela cheia do mesmo registro: as seções ficam em relevo
      // por cima dele em vez de branco sobre branco. A barra de cima segue como superfície.
      className="min-h-0 flex-1 overflow-y-auto overscroll-contain bg-canvas outline-none [--record-sticky-top:0px]"
    >
      {/* A mesma medida da página (`Page`): o conteúdo se organiza pelo espaço da janela, igual à tela cheia. */}
      <div className={cn("@container/page", className)}>{children}</div>
    </div>
  );
}
