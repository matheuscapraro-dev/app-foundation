import { useLocation } from "@tanstack/react-router";
import type { ReactNode } from "react";
import { Kbd } from "@foundation/ui/components/kbd";
import { Separator } from "@foundation/ui/components/separator";
import { SidebarTrigger, useSidebar } from "@foundation/ui/components/sidebar";
import { Tooltip, TooltipContent, TooltipTrigger } from "@foundation/ui/components/tooltip";
import { isActivePath, type Navigation } from "@foundation/app-shell/layout/navigation";
import { useOpenSection } from "@foundation/app-shell/layout/section-navigation";
import { TopProgress } from "@foundation/app-shell/layout/top-progress";

/**
 * O cabeçalho da área logada: o botão do menu (no monitor), o título do destino atual (da
 * navegação; sem destino, o nome do app), as ações do app à direita (`actions`, ex.: busca, avisos,
 * tema) e a barra de progresso.
 */
export function AppHeader({
  navigation,
  brandName,
  actions,
}: {
  navigation: Navigation;
  brandName: string;
  actions?: ReactNode;
}) {
  const pathname = useLocation({ select: (location) => location.pathname });
  const { isMobile } = useSidebar();
  const current = [...navigation.main, ...navigation.secondary].find((item) =>
    isActivePath(pathname, item.to),
  );
  // Dentro de uma seção (as configurações), o título diz também a página: "Configurações / Conta".
  const open = useOpenSection();
  const page = open?.section.groups.flatMap((group) => group.links).find((link) => link.to === pathname);

  return (
    // A altura inclui a área segura do topo (aparelhos com entalhe, app instalado): ver shell.css.
    <header
      data-slot="app-header"
      // Os respiros laterais contam a área segura: celular deitado, com o entalhe de lado.
      className="sticky top-0 z-10 flex h-(--app-header-height) shrink-0 items-center gap-2 border-b surface-glass pt-[env(safe-area-inset-top)] pr-[max(0.75rem,env(safe-area-inset-right))] pl-[max(0.75rem,env(safe-area-inset-left))] md:pr-[max(1rem,env(safe-area-inset-right))] md:pl-[max(1rem,env(safe-area-inset-left))]"
    >
      {/* No celular o menu abre pela barra de baixo ("Mais"); o botão aqui só faz sentido no monitor. */}
      {isMobile ? null : (
        <>
          <Tooltip>
            <TooltipTrigger render={<SidebarTrigger />} />
            <TooltipContent side="bottom">
              Menu <Kbd>Ctrl B</Kbd>
            </TooltipContent>
          </Tooltip>
          <Separator orientation="vertical" className="mx-1 data-vertical:h-4 data-vertical:self-center" />
        </>
      )}
      <span className="flex min-w-0 items-center gap-2 text-sm font-semibold">
        {current ? (
          <current.icon className="size-4 shrink-0 text-muted-foreground" aria-hidden="true" />
        ) : null}
        <span className="truncate">{current?.title ?? brandName}</span>
        {page && page.title !== current?.title ? (
          <>
            <span aria-hidden="true" className="text-muted-foreground">
              /
            </span>
            <span className="truncate font-normal text-muted-foreground">{page.title}</span>
          </>
        ) : null}
      </span>

      {actions ? <div className="ml-auto flex items-center gap-1.5">{actions}</div> : null}
      <TopProgress />
    </header>
  );
}
