import { useEffect, useRef } from "react";
import { Link, Outlet, useLocation } from "@tanstack/react-router";
import { useIsMobile } from "@foundation/ui/hooks/use-mobile";
import { cn } from "@foundation/ui/lib/utils";
import {
  useSectionNavigation,
  type SectionGroup,
  type SectionLink,
} from "@foundation/app-shell/layout/section-navigation";

/** Uma página das configurações no menu. `visible: false` esconde de quem não pode ver ou mudar aquilo. */
export type SettingsLink = SectionLink;

/** Um grupo do menu: "Você" (o que é da pessoa) e "Empresa" (o que vale para todos). */
export type SettingsGroup = SectionGroup;

/**
 * A moldura das configurações de todo app, com cada assunto numa página própria. No monitor e no tablet, o menu das
 * configurações ocupa a própria barra lateral do app (com um "Voltar" no topo): uma barra só e a página com a largura
 * toda. No celular, onde a barra é uma gaveta, o menu fica também numa faixa no topo que rola de lado, sempre à vista.
 * Fora da casca (numa prova), desenha a faixa acima da página.
 */
export function SettingsLayout({ groups }: { groups: SettingsGroup[] }) {
  const inSidebar = useSectionNavigation({ title: "Configurações", root: "/settings", groups });
  const isMobile = useIsMobile();

  return (
    <div className="flex min-w-0 flex-1 flex-col">
      {inSidebar && !isMobile ? null : <SettingsStrip groups={groups} />}
      <div className="flex min-w-0 flex-1 flex-col">
        <Outlet />
      </div>
    </div>
  );
}

/**
 * O menu numa faixa que rola de lado, com os grupos separados por um traço. A faixa rola até a página aberta: quem
 * chega por um link a um assunto do fim da lista vê onde está.
 */
function SettingsStrip({ groups }: { groups: SettingsGroup[] }) {
  const strip = useRef<HTMLElement>(null);
  const pathname = useLocation({ select: (location) => location.pathname });
  useEffect(() => {
    const nav = strip.current;
    const current = nav?.querySelector("[data-current]");
    if (!nav || !current) return;
    // Só a faixa rola, e de lado: scrollIntoView poderia mexer também na página.
    const bar = nav.getBoundingClientRect();
    const item = current.getBoundingClientRect();
    nav.scrollLeft += item.left + item.width / 2 - (bar.left + bar.width / 2);
  }, [pathname]);
  const visible = groups
    .map((group) => ({ ...group, links: group.links.filter((link) => link.visible !== false) }))
    .filter((group) => group.links.length > 0);

  return (
    <nav
      ref={strip}
      aria-label="Configurações"
      className="sticky top-(--app-header-height) z-[5] flex [scrollbar-width:none] gap-1 overflow-x-auto border-b surface-glass px-3 py-2"
    >
      {visible.map((group, index) => (
        <div key={group.title} className="flex shrink-0 items-center gap-1">
          {index > 0 ? <span aria-hidden="true" className="mx-1 h-5 w-px bg-border" /> : null}
          <span className="sr-only">{group.title}</span>
          <ul className="flex gap-1">
            {group.links.map((link) => (
              <li key={link.to} data-current={link.to === pathname || undefined}>
                <Link
                  to={link.to}
                  activeOptions={{ exact: true }}
                  className={cn(
                    "flex items-center gap-1.5 rounded-full px-3 py-1.5 text-sm whitespace-nowrap text-muted-foreground outline-none hover:bg-muted hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring pointer-coarse:py-2",
                    "aria-[current=page]:bg-primary aria-[current=page]:font-medium aria-[current=page]:text-primary-foreground",
                  )}
                >
                  <link.icon className="size-4 shrink-0" aria-hidden />
                  {link.title}
                </Link>
              </li>
            ))}
          </ul>
        </div>
      ))}
    </nav>
  );
}
