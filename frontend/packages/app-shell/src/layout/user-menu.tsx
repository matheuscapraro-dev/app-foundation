import { Link } from "@tanstack/react-router";
import {
  ChevronsUpDownIcon,
  LogOutIcon,
  MessageSquareWarningIcon,
  SettingsIcon,
  UserRoundCogIcon,
} from "lucide-react";
import { lazy, Suspense, type ReactNode } from "react";
import { Avatar, AvatarFallback } from "@foundation/ui/components/avatar";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuGroup,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@foundation/ui/components/dropdown-menu";
import {
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
  useSidebar,
} from "@foundation/ui/components/sidebar";
import { externalLoginUrl } from "@foundation/app-shell/identity/client";
import { useAuthOptions, useLogout } from "@foundation/app-shell/identity/queries";
import { useMe } from "@foundation/app-shell/identity/session";
import { leaveApp } from "@foundation/app-shell/lib/navigation";
import { openAfterOverlaysClose, useReportEntry } from "@foundation/app-shell/lib/report-entry";
import { initials } from "@foundation/app-shell/lib/text";

// Só quem está em mais de uma empresa baixa o seletor de empresa.
const TenantSwitcherItems = lazy(() =>
  import("@foundation/app-shell/account/tenant-switcher").then((module) => ({
    default: module.TenantSwitcherItems,
  })),
);

/**
 * O menu da conta, no pé da barra lateral: quem é, a troca de empresa (para quem está em mais de
 * uma), as configurações, "Reportar ou sugerir" (nos apps com o botão Reportar), o que o app quiser acrescentar (`children`, ex.: o tema), trocar de conta
 * no provedor de identidade e sair.
 */
export function UserMenu({
  settingsPath = "/settings",
  children,
}: {
  settingsPath?: string;
  children?: ReactNode;
}) {
  const me = useMe();
  const { isMobile } = useSidebar();
  const logout = useLogout();
  const provider = useAuthOptions().data?.provider;
  const report = useReportEntry();

  return (
    <SidebarMenu>
      <SidebarMenuItem>
        <DropdownMenu>
          <DropdownMenuTrigger render={<SidebarMenuButton size="lg" aria-label={`Conta de ${me.name}`} />}>
            <Avatar className="size-8 rounded-lg after:rounded-lg">
              <AvatarFallback className="rounded-lg">{initials(me.name)}</AvatarFallback>
            </Avatar>
            <span className="grid flex-1 text-left leading-tight">
              <span className="truncate font-medium">{me.name}</span>
              <span className="truncate text-xs text-sidebar-foreground/70">{me.email}</span>
            </span>
            <ChevronsUpDownIcon className="ml-auto" />
          </DropdownMenuTrigger>
          <DropdownMenuContent
            side={isMobile ? "top" : "right"}
            align="end"
            sideOffset={8}
            className="min-w-56"
          >
            <DropdownMenuGroup>
              <DropdownMenuLabel className="font-normal">
                <span className="block truncate font-medium text-foreground">{me.name}</span>
                <span className="block truncate">{me.email}</span>
              </DropdownMenuLabel>
            </DropdownMenuGroup>
            <DropdownMenuSeparator />
            {me.memberships.length > 1 ? (
              <Suspense fallback={null}>
                <TenantSwitcherItems />
              </Suspense>
            ) : null}
            <DropdownMenuGroup>
              <DropdownMenuItem render={<Link to={settingsPath} />}>
                <SettingsIcon />
                Configurações
              </DropdownMenuItem>
              {report ? (
                // O menu fecha antes: o print sai com a tela como a pessoa a via, sem o menu por cima.
                <DropdownMenuItem onClick={() => openAfterOverlaysClose(() => report())}>
                  <MessageSquareWarningIcon />
                  Reportar ou sugerir
                </DropdownMenuItem>
              ) : null}
            </DropdownMenuGroup>
            {children ? (
              <>
                <DropdownMenuSeparator />
                {children}
              </>
            ) : null}
            <DropdownMenuSeparator />
            <DropdownMenuGroup>
              {provider ? (
                // O provedor de identidade pergunta com qual conta entrar; ao voltar, a sessão desta sai.
                <DropdownMenuItem onClick={() => leaveApp(externalLoginUrl(provider, { intent: "switch" }))}>
                  <UserRoundCogIcon />
                  Trocar de conta
                </DropdownMenuItem>
              ) : null}
              <DropdownMenuItem disabled={logout.isPending} onClick={() => logout.mutate()}>
                <LogOutIcon />
                Sair
              </DropdownMenuItem>
            </DropdownMenuGroup>
          </DropdownMenuContent>
        </DropdownMenu>
      </SidebarMenuItem>
    </SidebarMenu>
  );
}
