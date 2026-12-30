import { createContext, use, type ComponentProps, type ReactNode } from "react";
import { XIcon } from "lucide-react";
import { Button } from "@foundation/ui/components/button";
import {
  Drawer,
  DrawerClose,
  DrawerContent,
  DrawerDescription,
  DrawerHeader,
  DrawerTitle,
} from "@foundation/ui/components/drawer";
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from "@foundation/ui/components/sheet";
import { useDiscardGuard } from "@foundation/ui/composed/discard-guard";
import { useIsMobile } from "@foundation/ui/hooks/use-mobile";
import { cn } from "@foundation/ui/lib/utils";

const MobileContext = createContext(false);

type SidePanelProps = {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** `SidePanelHeader` seguido de `SidePanelBody`. */
  children: ReactNode;
  /**
   * `false`: no monitor, a tela ao lado continua usável enquanto o painel está aberto (a ajuda do
   * app): sem fundo escurecido, sem prender o foco e sem fechar ao clicar fora. No celular o painel
   * cobre a tela e continua modal.
   */
  modal?: boolean;
  /**
   * `true` no painel que tem um formulário com botão de salvar: com um campo alterado, fechar sem querer
   * (clique fora, Esc, arrastar a folha) pergunta antes de descartar. Desligado por padrão, porque muito
   * painel só mostra ou salva sozinho a cada mudança.
   */
  confirmDiscard?: boolean;
};

/**
 * Painel para mostrar ou editar um item sem sair da tela em que a pessoa está (um negócio do
 * quadro, um contato da lista). No monitor desliza da lateral direita; no celular sobe de baixo,
 * quase até o topo, e fecha arrastando para baixo. O conteúdo rola por dentro; o cabeçalho fica.
 */
export function SidePanel({
  open,
  onOpenChange,
  children,
  modal = true,
  confirmDiscard = false,
}: SidePanelProps) {
  const isMobile = useIsMobile();
  const guard = useDiscardGuard(open, onOpenChange, confirmDiscard);

  if (isMobile) {
    return (
      <MobileContext value={true}>
        <Drawer open={open} onOpenChange={guard.onOpenChange} showSwipeHandle>
          <DrawerContent
            data-slot="side-panel"
            // Deixa uma faixa do que está atrás à mostra: a pessoa sabe que continua na mesma tela.
            className="h-[calc(100dvh-max(1.5rem,env(safe-area-inset-top)))] max-h-[calc(100dvh-max(1.5rem,env(safe-area-inset-top)))]"
          >
            {guard.wrap(children)}
          </DrawerContent>
        </Drawer>
      </MobileContext>
    );
  }

  return (
    <MobileContext value={false}>
      <Sheet open={open} onOpenChange={guard.onOpenChange} modal={modal} disablePointerDismissal={!modal}>
        <SheetContent
          data-slot="side-panel"
          overlay={modal}
          className="gap-0 data-[side=right]:w-full data-[side=right]:sm:max-w-md"
        >
          {guard.wrap(children)}
        </SheetContent>
      </Sheet>
    </MobileContext>
  );
}

/**
 * Título e subtítulo do painel. O título é obrigatório: é o nome que leitores de tela anunciam ao
 * abrir. O subtítulo aceita texto ou elementos (um selo de situação, por exemplo).
 */
export function SidePanelHeader({ title, description }: { title: string; description?: ReactNode }) {
  const isMobile = use(MobileContext);

  if (isMobile) {
    return (
      <DrawerHeader className="relative gap-1 border-b px-5 pt-1 pr-14 pb-4 group-data-[swipe-axis=y]/drawer-popup:text-left">
        <DrawerTitle className="text-lg leading-tight font-semibold tracking-tight">{title}</DrawerTitle>
        {description ? (
          <DrawerDescription render={<div />} className="flex flex-wrap items-center gap-2 text-wrap">
            {description}
          </DrawerDescription>
        ) : null}
        {/* Fechar pelo botão continua existindo: nem todo mundo descobre (ou consegue) o arrasto. */}
        <DrawerClose
          render={
            <Button variant="ghost" size="icon-sm" className="absolute top-0 right-3 text-muted-foreground" />
          }
        >
          <XIcon />
          <span className="sr-only">Fechar</span>
        </DrawerClose>
      </DrawerHeader>
    );
  }

  return (
    <SheetHeader className="border-b">
      <SheetTitle className="pr-8">{title}</SheetTitle>
      {description ? (
        <SheetDescription render={<div />} className="flex flex-wrap items-center gap-2">
          {description}
        </SheetDescription>
      ) : null}
    </SheetHeader>
  );
}

export function SidePanelBody({ className, ...props }: ComponentProps<"div">) {
  return (
    <div
      data-slot="side-panel-body"
      className={cn(
        "flex min-h-0 flex-1 flex-col gap-6 overflow-y-auto overscroll-contain p-5 pb-[max(1.25rem,env(safe-area-inset-bottom))]",
        className,
      )}
      {...props}
    />
  );
}
