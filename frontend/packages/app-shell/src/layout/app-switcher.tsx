import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { CheckIcon, ChevronsUpDownIcon, LayoutGridIcon } from "lucide-react";
import type { ComponentProps, ReactNode } from "react";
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
import { Skeleton } from "@foundation/ui/components/skeleton";
import { ecosystemAppsOptions, useCentralIdentity } from "@foundation/app-shell/identity/queries";
import { useMe } from "@foundation/app-shell/identity/session";
import type { EcosystemApp } from "@foundation/app-shell/identity/types";

const APPS_GROUP = "apps";

/**
 * O topo da barra lateral: a empresa ativa com a marca do app e, ao abrir, o menu de troca de app,
 * com os outros apps do ecossistema que a pessoa pode abrir e a página inicial com todos. A lista vem
 * da API do app (`GET /auth/apps`) e só é pedida quando a pessoa chega perto do menu; enquanto
 * carrega, e se a API não a tiver, o menu mostra este app e a página inicial. O menu tem largura fixa
 * para a descrição de cada app caber em até duas linhas.
 */
export function AppSwitcher({ brandName, brandMark }: { brandName: string; brandMark: ReactNode }) {
  const me = useMe();
  const { isMobile, setOpenMobile } = useSidebar();
  const queryClient = useQueryClient();
  // Passou o ponteiro ou o foco: a lista começa a carregar antes do clique.
  const warmUp = () => void queryClient.prefetchQuery(ecosystemAppsOptions);

  return (
    <SidebarMenu>
      <SidebarMenuItem>
        <DropdownMenu onOpenChange={(open) => (open ? warmUp() : undefined)}>
          <DropdownMenuTrigger
            render={
              <SidebarMenuButton
                size="lg"
                tooltip={`${brandName} · ${me.tenant.name}`}
                aria-label={`Trocar de app. Você está no ${brandName}, na empresa ${me.tenant.name}`}
                onPointerEnter={warmUp}
                onFocus={warmUp}
              />
            }
          >
            {brandMark}
            <span className="grid flex-1 text-left leading-tight">
              <span className="truncate font-semibold">{me.tenant.name}</span>
              <span className="truncate text-xs text-sidebar-foreground/70">{brandName}</span>
            </span>
            <ChevronsUpDownIcon className="ml-auto text-sidebar-foreground/70" aria-hidden="true" />
          </DropdownMenuTrigger>
          <DropdownMenuContent
            side={isMobile ? "bottom" : "right"}
            align="start"
            sideOffset={8}
            className="w-80 max-w-[calc(100vw-2rem)]"
          >
            <AppSwitcherItems brandName={brandName} onNavigate={() => setOpenMobile(false)} />
          </DropdownMenuContent>
        </DropdownMenu>
      </SidebarMenuItem>
    </SidebarMenu>
  );
}

/** O conteúdo do menu. Só existe com o menu aberto, e por isso a lista só é lida aí. */
function AppSwitcherItems({ brandName, onNavigate }: { brandName: string; onNavigate: () => void }) {
  const apps = useQuery(ecosystemAppsOptions);
  const { central } = useCentralIdentity();
  const all = apps.data?.apps ?? [];
  const others = all.filter((app) => app.group === APPS_GROUP && !app.current);
  const platform = all.filter((app) => app.group !== APPS_GROUP);

  return (
    <>
      <DropdownMenuGroup>
        <DropdownMenuLabel>Apps</DropdownMenuLabel>
        <DropdownMenuItem render={<Link to="/" onClick={onNavigate} />}>
          <AppTile name={brandName} />
          <span className="min-w-0 flex-1 truncate font-medium">{brandName}</span>
          <CheckIcon className="ml-auto" aria-hidden="true" />
          <span className="sr-only">(você está aqui)</span>
        </DropdownMenuItem>
        {apps.isPending ? (
          <div className="space-y-2 px-2 py-1.5" role="status" aria-label="Carregando os outros apps">
            <Skeleton className="h-6 w-full" />
            <Skeleton className="h-6 w-3/4" />
          </div>
        ) : (
          others.map((app) => <AppLink key={app.id} app={app} />)
        )}
      </DropdownMenuGroup>
      {platform.length > 0 ? (
        <>
          <DropdownMenuSeparator />
          <DropdownMenuGroup>
            <DropdownMenuLabel>Administração</DropdownMenuLabel>
            {platform.map((app) => (
              <AppLink key={app.id} app={app} />
            ))}
          </DropdownMenuGroup>
        </>
      ) : null}
      {central?.homeUrl ? (
        <>
          <DropdownMenuSeparator />
          <DropdownMenuGroup>
            <DropdownMenuItem render={outsideLink(central.homeUrl)}>
              <LayoutGridIcon aria-hidden="true" />
              Todos os apps
            </DropdownMenuItem>
          </DropdownMenuGroup>
        </>
      ) : null}
    </>
  );
}

/**
 * O item do menu como link de verdade para fora do app (outro app, a página inicial), para o clique
 * do meio e o "abrir em nova aba" valerem. O conteúdo é o do item.
 */
function outsideLink(href: string) {
  return function OutsideLink({ children, ...props }: ComponentProps<"a">) {
    return (
      <a {...props} href={href}>
        {children}
      </a>
    );
  };
}

/** Um app para onde ir. */
function AppLink({ app }: { app: EcosystemApp }) {
  return (
    <DropdownMenuItem render={outsideLink(app.url)}>
      <AppTile name={app.name} />
      <span className="grid min-w-0 flex-1 leading-tight">
        <span className="truncate font-medium">{app.name}</span>
        {app.description ? (
          <span className="line-clamp-2 text-xs text-muted-foreground">{app.description}</span>
        ) : null}
      </span>
    </DropdownMenuItem>
  );
}

/** A inicial do app num quadrado: a lista do ecossistema não traz ícone. */
function AppTile({ name }: { name: string }) {
  return (
    <span
      aria-hidden="true"
      className="flex size-6 shrink-0 items-center justify-center rounded-md border bg-background text-xs font-semibold text-foreground"
    >
      {name.trim().charAt(0).toUpperCase()}
    </span>
  );
}
