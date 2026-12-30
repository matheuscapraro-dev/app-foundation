import type { LucideIcon } from "lucide-react";

/** Um destino do menu. A rota (`to`) precisa existir no roteador do app. */
export type NavigationItem = {
  title: string;
  /** O nome na barra de baixo do celular, quando o título não cabe nela. */
  shortTitle?: string;
  to: string;
  icon: LucideIcon;
  /** Permissão necessária para o item aparecer. Sem ela, aparece para todos. */
  permission?: string;
  /** Fica fora da barra de baixo do celular (que tem lugar para poucos); continua no "Mais". */
  menuOnlyOnMobile?: boolean;
};

/** A navegação do app: os destinos principais e, embaixo na barra lateral, os de configuração. */
export type Navigation = { main: NavigationItem[]; secondary: NavigationItem[] };

/** Os números ao lado dos destinos (ex.: não lidas), pelo `to` de cada um. */
export type NavigationBadges = Partial<Record<string, number>>;

export function isActivePath(pathname: string, to: string): boolean {
  return to === "/" ? pathname === "/" : pathname === to || pathname.startsWith(`${to}/`);
}

export function visibleTo(items: NavigationItem[], permissions: readonly string[]): NavigationItem[] {
  return items.filter((item) => !item.permission || permissions.includes(item.permission));
}

/** "3", ou "99+" quando não cabe. */
export function badgeText(count: number): string {
  return count > 99 ? "99+" : String(count);
}
