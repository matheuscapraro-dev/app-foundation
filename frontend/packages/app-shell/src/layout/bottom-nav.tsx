import { Link, useLocation } from "@tanstack/react-router";
import { MenuIcon, type LucideIcon } from "lucide-react";
import type { ReactNode } from "react";
import { useSidebar } from "@foundation/ui/components/sidebar";
import { cn } from "@foundation/ui/lib/utils";
import { useMe } from "@foundation/app-shell/identity/session";
import {
  badgeText,
  isActivePath,
  visibleTo,
  type Navigation,
  type NavigationBadges,
} from "@foundation/app-shell/layout/navigation";

/**
 * A navegação do celular: os destinos principais embaixo, ao alcance do polegar, e um "Mais" que abre
 * o menu completo (destinos secundários, empresa e conta). No monitor não existe: a barra lateral faz
 * esse papel. A altura entra em `--app-bottom-nav-height` (shell.css) enquanto a barra está na tela,
 * para o conteúdo e os avisos não ficarem escondidos atrás dela.
 */
export function BottomNav({
  navigation,
  badges = {},
}: {
  navigation: Navigation;
  badges?: NavigationBadges;
}) {
  const me = useMe();
  const { isMobile, openMobile, setOpenMobile } = useSidebar();
  const pathname = useLocation({ select: (location) => location.pathname });

  if (!isMobile) {
    return null;
  }

  const items = visibleTo(navigation.main, me.permissions).filter((item) => !item.menuOnlyOnMobile);
  const inMenu = visibleTo(navigation.secondary, me.permissions).some((item) =>
    isActivePath(pathname, item.to),
  );

  return (
    <nav
      data-slot="bottom-nav"
      aria-label="Navegação principal"
      className="fixed inset-x-0 bottom-0 z-20 border-t surface-glass pb-[env(safe-area-inset-bottom)]"
    >
      <ul className="flex h-14 items-stretch">
        {items.map((item) => {
          const active = isActivePath(pathname, item.to);
          return (
            <li key={item.to} className="min-w-0 flex-1">
              <Link to={item.to} aria-current={active ? "page" : undefined} className={itemClass(active)}>
                <NavItemContent icon={item.icon} active={active} badge={badges[item.to]}>
                  {item.shortTitle ?? item.title}
                </NavItemContent>
              </Link>
            </li>
          );
        })}
        <li className="min-w-0 flex-1">
          <button
            type="button"
            onClick={() => setOpenMobile(true)}
            aria-expanded={openMobile}
            aria-haspopup="dialog"
            className={itemClass(inMenu)}
          >
            <NavItemContent icon={MenuIcon} active={inMenu}>
              Mais
            </NavItemContent>
          </button>
        </li>
      </ul>
    </nav>
  );
}

const itemClass = (active: boolean) =>
  cn(
    "flex h-full w-full flex-col items-center justify-center gap-1 rounded-md text-[0.6875rem] leading-none font-medium transition-colors outline-none select-none focus-visible:ring-3 focus-visible:ring-ring/50",
    active ? "text-primary" : "text-muted-foreground active:text-foreground",
  );

/** Ícone numa pílula (acesa no destino atual) e o nome embaixo. */
function NavItemContent({
  icon: Icon,
  active,
  badge,
  children,
}: {
  icon: LucideIcon;
  active: boolean;
  badge?: number;
  children: ReactNode;
}) {
  return (
    <>
      <span
        className={cn(
          "relative flex h-7 w-12 items-center justify-center rounded-full transition-colors",
          active && "bg-primary/10",
        )}
      >
        <Icon className="size-5" aria-hidden="true" />
        {badge ? (
          <span
            className="absolute -top-1 right-1 flex h-4 min-w-4 items-center justify-center rounded-full bg-primary px-1 text-[0.625rem] font-semibold text-primary-foreground"
            aria-label={`${badge} não lidas`}
          >
            {badgeText(badge)}
          </span>
        ) : null}
      </span>
      <span className="max-w-full truncate px-1">{children}</span>
    </>
  );
}
