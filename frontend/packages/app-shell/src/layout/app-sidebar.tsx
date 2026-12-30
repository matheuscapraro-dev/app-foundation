import { Link, useLocation } from "@tanstack/react-router";
import { ArrowLeftIcon } from "lucide-react";
import type { ReactNode } from "react";
import {
  Sidebar,
  SidebarContent,
  SidebarFooter,
  SidebarGroup,
  SidebarGroupContent,
  SidebarGroupLabel,
  SidebarHeader,
  SidebarMenu,
  SidebarMenuBadge,
  SidebarMenuButton,
  SidebarMenuItem,
  SidebarRail,
  useSidebar,
} from "@foundation/ui/components/sidebar";
import { useMe } from "@foundation/app-shell/identity/session";
import { AppSwitcher } from "@foundation/app-shell/layout/app-switcher";
import { useOpenSection, type SectionNavigation } from "@foundation/app-shell/layout/section-navigation";
import {
  badgeText,
  isActivePath,
  visibleTo,
  type Navigation,
  type NavigationBadges,
  type NavigationItem,
} from "@foundation/app-shell/layout/navigation";

/**
 * A barra lateral: a empresa ativa com a marca do app no topo (que abre o menu de troca de app), os destinos que a pessoa pode ver e,
 * no pé, o menu da conta (`footer`). Dentro de uma seção com menu próprio (as configurações), os destinos do app dão
 * lugar aos da seção, com um "Voltar" no topo: uma barra só, e a tela fica com a largura toda.
 */
export function AppSidebar({
  navigation,
  badges = {},
  brandName,
  brandMark,
  footer,
}: {
  navigation: Navigation;
  badges?: NavigationBadges;
  brandName: string;
  brandMark: ReactNode;
  footer: ReactNode;
}) {
  const me = useMe();
  const open = useOpenSection();

  return (
    <Sidebar collapsible="icon">
      <SidebarHeader>
        <AppSwitcher brandName={brandName} brandMark={brandMark} />
      </SidebarHeader>

      <SidebarContent>
        {open ? (
          <SectionContent section={open.section} backTo={open.backTo} />
        ) : (
          <AppContent navigation={navigation} badges={badges} permissions={me.permissions} />
        )}
      </SidebarContent>

      <SidebarFooter>{footer}</SidebarFooter>
      <SidebarRail />
    </Sidebar>
  );
}

function AppContent({
  navigation,
  badges,
  permissions,
}: {
  navigation: Navigation;
  badges: NavigationBadges;
  permissions: readonly string[];
}) {
  return (
    <>
      <NavigationGroup label="Menu" items={visibleTo(navigation.main, permissions)} badges={badges} />
      <NavigationGroup
        items={visibleTo(navigation.secondary, permissions)}
        badges={badges}
        className="mt-auto"
      />
    </>
  );
}

/** O menu de uma seção: "Voltar" para a última tela fora dela e os grupos, com o item da página aberta marcado. */
function SectionContent({ section, backTo }: { section: SectionNavigation; backTo: string }) {
  const pathname = useLocation({ select: (location) => location.pathname });
  const { setOpenMobile } = useSidebar();

  return (
    <>
      <SidebarGroup>
        <SidebarMenu>
          <SidebarMenuItem>
            <SidebarMenuButton
              tooltip="Voltar"
              render={<Link to={backTo} onClick={() => setOpenMobile(false)} />}
            >
              <ArrowLeftIcon />
              <span>Voltar</span>
            </SidebarMenuButton>
          </SidebarMenuItem>
        </SidebarMenu>
      </SidebarGroup>
      {section.groups.map((group) => {
        const links = group.links.filter((link) => link.visible !== false);
        if (links.length === 0) return null;
        return (
          <SidebarGroup key={group.title}>
            <SidebarGroupLabel>{group.title}</SidebarGroupLabel>
            <SidebarGroupContent>
              <SidebarMenu aria-label={`${section.title}: ${group.title}`}>
                {links.map((link) => (
                  <SidebarMenuItem key={link.to}>
                    <SidebarMenuButton
                      isActive={pathname === link.to}
                      tooltip={link.title}
                      render={
                        <Link
                          to={link.to}
                          aria-current={pathname === link.to ? "page" : undefined}
                          onClick={() => setOpenMobile(false)}
                        />
                      }
                    >
                      <link.icon />
                      <span>{link.title}</span>
                    </SidebarMenuButton>
                  </SidebarMenuItem>
                ))}
              </SidebarMenu>
            </SidebarGroupContent>
          </SidebarGroup>
        );
      })}
    </>
  );
}

function NavigationGroup({
  label,
  items,
  badges,
  className,
}: {
  label?: string;
  items: NavigationItem[];
  badges: NavigationBadges;
  className?: string;
}) {
  const pathname = useLocation({ select: (location) => location.pathname });
  const { setOpenMobile } = useSidebar();

  if (items.length === 0) {
    return null;
  }

  return (
    <SidebarGroup className={className}>
      {label ? <SidebarGroupLabel>{label}</SidebarGroupLabel> : null}
      <SidebarGroupContent>
        <SidebarMenu>
          {items.map((item) => (
            <SidebarMenuItem key={item.to}>
              <SidebarMenuButton
                isActive={isActivePath(pathname, item.to)}
                tooltip={item.title}
                // No celular a barra é uma gaveta: fecha ao escolher o destino.
                render={<Link to={item.to} onClick={() => setOpenMobile(false)} />}
              >
                <item.icon />
                <span>{item.title}</span>
              </SidebarMenuButton>
              {badges[item.to] ? (
                <SidebarMenuBadge aria-label={`${badges[item.to]} não lidas`}>
                  {badgeText(badges[item.to]!)}
                </SidebarMenuBadge>
              ) : null}
            </SidebarMenuItem>
          ))}
        </SidebarMenu>
      </SidebarGroupContent>
    </SidebarGroup>
  );
}
