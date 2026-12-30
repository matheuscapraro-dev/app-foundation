import { HouseIcon, SettingsIcon, UsersRoundIcon } from "lucide-react";
import type {
  Navigation,
  NavigationItem as ShellNavigationItem,
} from "@foundation/app-shell/layout/navigation";
import { Permission } from "@/features/session/model";

/** Os destinos fixos do app. Precisam existir em app/router.tsx. */
export type NavigationPath = "/" | "/team" | "/settings";

/** Um destino do menu (o da casca), com o caminho restrito aos destinos do app. */
export type NavigationItem = ShellNavigationItem & { to: NavigationPath };

/**
 * Fonte única da navegação: a barra lateral, o título do cabeçalho e a barra de baixo leem daqui. Um
 * módulo novo entra no produto acrescentando um item nesta lista (e a rota no roteador).
 */
export const mainNavigation: NavigationItem[] = [{ title: "Início", to: "/", icon: HouseIcon }];

export const secondaryNavigation: NavigationItem[] = [
  { title: "Equipe", to: "/team", icon: UsersRoundIcon, permission: Permission.UsersManage },
  { title: "Configurações", to: "/settings", icon: SettingsIcon },
];

export const allNavigation = [...mainNavigation, ...secondaryNavigation];

/** A navegação que a casca da plataforma desenha (barra lateral, cabeçalho, barra de baixo). */
export const navigation: Navigation = { main: mainNavigation, secondary: secondaryNavigation };

export { isActivePath, visibleTo } from "@foundation/app-shell/layout/navigation";
