import { createContext, use, type ComponentProps, type ReactNode } from "react";
import { Button } from "@foundation/ui/components/button";
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@foundation/ui/components/dialog";
import { useDiscardGuard } from "@foundation/ui/composed/discard-guard";
import {
  Drawer,
  DrawerClose,
  DrawerContent,
  DrawerDescription,
  DrawerFooter,
  DrawerHeader,
  DrawerTitle,
} from "@foundation/ui/components/drawer";
import { useIsMobile } from "@foundation/ui/hooks/use-mobile";

const MobileContext = createContext(false);

const DESKTOP_WIDTH = {
  md: "sm:max-w-md",
  lg: "sm:max-w-lg",
  xl: "sm:max-w-xl",
} as const;

type ResponsiveDialogProps = {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  description?: string;
  /** A largura no monitor (no celular é sempre a tela toda). `lg`/`xl` para formulário com texto longo ou código. */
  size?: keyof typeof DESKTOP_WIDTH;
  /** Pergunta antes de fechar sem querer com um formulário alterado (padrão). `false` desliga. */
  confirmDiscard?: boolean;
  /** Há mudança sem salvar feita por botão (mover, incluir, tirar), que a digitação não mostra. */
  unsaved?: boolean;
  children: ReactNode;
};

/**
 * Algo que abre por cima da tela: diálogo centralizado no monitor, folha que sobe de baixo no
 * celular (onde um diálogo pequeno no meio fica difícil de alcançar com o polegar). Mesma API
 * nos dois, então a tela que usa não precisa saber em qual aparelho está.
 */
export function ResponsiveDialog({
  open,
  onOpenChange,
  title,
  description,
  size = "md",
  confirmDiscard = true,
  unsaved = false,
  children,
}: ResponsiveDialogProps) {
  const isMobile = useIsMobile();
  const guard = useDiscardGuard(open, onOpenChange, confirmDiscard, unsaved);

  if (isMobile) {
    return (
      <MobileContext value={true}>
        {/* A alça no topo diz "isto desliza": arrastar para baixo fecha, como nos apps nativos. */}
        <Drawer open={open} onOpenChange={guard.onOpenChange} showSwipeHandle>
          <DrawerContent>
            <DrawerHeader className="pt-1">
              <DrawerTitle>{title}</DrawerTitle>
              {description ? <DrawerDescription>{description}</DrawerDescription> : null}
            </DrawerHeader>
            {/* O respiro de baixo conta a área segura (sem rodapé, é aqui que o conteúdo termina). */}
            <div className="min-h-0 flex-1 overflow-y-auto overscroll-contain p-4 pb-[max(1rem,env(safe-area-inset-bottom))]">
              {guard.wrap(children)}
            </div>
          </DrawerContent>
        </Drawer>
      </MobileContext>
    );
  }

  return (
    <MobileContext value={false}>
      <Dialog open={open} onOpenChange={guard.onOpenChange}>
        <DialogContent className={DESKTOP_WIDTH[size]}>
          <DialogHeader>
            <DialogTitle>{title}</DialogTitle>
            {description ? <DialogDescription>{description}</DialogDescription> : null}
          </DialogHeader>
          {guard.wrap(children)}
        </DialogContent>
      </Dialog>
    </MobileContext>
  );
}

/** Rodapé com as ações. Fica dentro do conteúdo para poder morar dentro de um <form>. */
export function ResponsiveDialogFooter({ children }: { children: ReactNode }) {
  const isMobile = use(MobileContext);
  return isMobile ? (
    <DrawerFooter className="sticky -bottom-4 -mx-4 -mb-4 border-t bg-popover p-4 pb-[max(1rem,env(safe-area-inset-bottom))]">
      {children}
    </DrawerFooter>
  ) : (
    <DialogFooter>{children}</DialogFooter>
  );
}

/** Botão que fecha sem concluir (ex.: "Cancelar"). */
export function ResponsiveDialogClose({ children, ...props }: ComponentProps<typeof Button>) {
  const isMobile = use(MobileContext);
  const button = <Button type="button" variant="outline" {...props} />;
  return isMobile ? (
    <DrawerClose render={button}>{children}</DrawerClose>
  ) : (
    <DialogClose render={button}>{children}</DialogClose>
  );
}
