import { Outlet } from "@tanstack/react-router";
import { lazy, Suspense, type ReactNode } from "react";
import { SidebarInset, SidebarProvider } from "@foundation/ui/components/sidebar";
import { TooltipProvider } from "@foundation/ui/components/tooltip";
import { MeContext } from "@foundation/app-shell/identity/session";
import type { CurrentUser } from "@foundation/app-shell/identity/types";
import { AppHeader } from "@foundation/app-shell/layout/app-header";
import { AppSidebar } from "@foundation/app-shell/layout/app-sidebar";
import { BottomNav } from "@foundation/app-shell/layout/bottom-nav";
import { SectionNavigationProvider } from "@foundation/app-shell/layout/section-navigation-provider";
import type { Navigation, NavigationBadges } from "@foundation/app-shell/layout/navigation";
import { UserMenu } from "@foundation/app-shell/layout/user-menu";

// Só quem ainda não confirmou o e-mail baixa a faixa.
const EmailVerificationBanner = lazy(() =>
  import("@foundation/app-shell/account/email-verification-banner").then((module) => ({
    default: module.EmailVerificationBanner,
  })),
);

const WIDE_SCREEN = "(min-width: 1024px)";

/**
 * A barra lateral guarda o estado (aberta ou recolhida) num cookie; aqui ele é lido de volta. Sem
 * escolha guardada, no tablet ela começa recolhida (só os ícones), para sobrar espaço para a tela.
 */
const sidebarStartsOpen = () => {
  const saved = document.cookie.split("; ").find((cookie) => cookie.startsWith("sidebar_state="));
  return saved ? saved !== "sidebar_state=false" : window.matchMedia(WIDE_SCREEN).matches;
};

/**
 * A casca da área logada de todo app do ecossistema: barra lateral (marca, destinos, conta), cabeçalho
 * (título do destino, ações do app, progresso), barra de baixo no celular, a faixa de e-mail não
 * confirmado e a tela da vez. O app dá quem está logado (`me`, que vira o `MeContext`), a navegação,
 * a marca, os números do menu (`badges`), as ações do cabeçalho, o que entra no menu da conta e o
 * que fica por cima de tudo (`overlays`, ex.: a paleta de comandos).
 */
export function AppLayout({
  me,
  navigation,
  brandName,
  brandMark,
  badges,
  headerActions,
  userMenuItems,
  overlays,
  children = <Outlet />,
}: {
  me: CurrentUser;
  navigation: Navigation;
  brandName: string;
  brandMark: ReactNode;
  badges?: NavigationBadges;
  headerActions?: ReactNode;
  userMenuItems?: ReactNode;
  overlays?: ReactNode;
  children?: ReactNode;
}) {
  return (
    <MeContext value={me}>
      {/* As dicas (tooltips) só existem na área logada; o provedor mora aqui para o login não baixá-las. */}
      <TooltipProvider>
        <SidebarProvider defaultOpen={sidebarStartsOpen()}>
          <SectionNavigationProvider>
            <a
              href="#conteudo"
              className="sr-only focus-visible:not-sr-only focus-visible:fixed focus-visible:top-2 focus-visible:left-2 focus-visible:z-50 focus-visible:rounded-md focus-visible:bg-background focus-visible:px-3 focus-visible:py-2 focus-visible:text-sm focus-visible:shadow-md"
            >
              Pular para o conteúdo
            </a>
            <AppSidebar
              navigation={navigation}
              badges={badges}
              brandName={brandName}
              brandMark={brandMark}
              footer={<UserMenu>{userMenuItems}</UserMenu>}
            />
            {/* No celular a barra de baixo é fixa: o conteúdo termina acima dela (ver shell.css). */}
            <SidebarInset className="pb-(--app-bottom-nav-height)">
              <AppHeader navigation={navigation} brandName={brandName} actions={headerActions} />
              {/* Só esta área anima na troca de tela; a casca em volta fica parada. */}
              <div id="conteudo" data-view-transition="page" className="flex flex-1 flex-col">
                {me.emailVerified ? null : (
                  <Suspense fallback={null}>
                    <EmailVerificationBanner />
                  </Suspense>
                )}
                {children}
              </div>
            </SidebarInset>
            <BottomNav navigation={navigation} badges={badges} />
            {overlays}
          </SectionNavigationProvider>
        </SidebarProvider>
      </TooltipProvider>
    </MeContext>
  );
}
