import type { RefObject } from "react";
import { Drawer, DrawerContent, DrawerTitle } from "@foundation/ui/components/drawer";
import { Popover, PopoverContent } from "@foundation/ui/components/popover";
import { useIsMobile } from "@foundation/ui/hooks/use-mobile";
import { NotificationList } from "@foundation/app-shell/notifications/notification-list";

export type NotificationPanelProps = {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** O sino: no monitor o painel abre preso a ele. */
  anchor: RefObject<HTMLElement | null>;
};

/**
 * Onde a lista de avisos abre: ao lado do sino no monitor; numa folha que sobe de baixo no celular, mais
 * fácil de alcançar com o polegar. Baixado só na primeira vez que abre.
 */
export function NotificationPanel({ open, onOpenChange, anchor }: NotificationPanelProps) {
  const isMobile = useIsMobile();
  const close = () => onOpenChange(false);

  if (isMobile) {
    return (
      <Drawer open={open} onOpenChange={onOpenChange} showSwipeHandle>
        <DrawerContent className="max-h-[85dvh]">
          {/* O título visível fica na lista; este dá nome à folha para o leitor de tela. */}
          <DrawerTitle className="sr-only">Avisos</DrawerTitle>
          <NotificationList onNavigate={close} />
        </DrawerContent>
      </Drawer>
    );
  }

  return (
    <Popover
      open={open}
      onOpenChange={(next, details) => {
        // O clique no próprio sino é "fora" do painel: quem fecha nesse caso é o sino.
        const target = details.event?.target;
        if (!next && target instanceof Node && anchor.current?.contains(target)) return;
        onOpenChange(next);
      }}
    >
      <PopoverContent anchor={anchor} align="end" className="w-96 gap-0 p-0" aria-label="Avisos">
        <NotificationList onNavigate={close} />
      </PopoverContent>
    </Popover>
  );
}
