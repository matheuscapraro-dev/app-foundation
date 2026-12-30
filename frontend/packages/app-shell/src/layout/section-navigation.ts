import type { LucideIcon } from "lucide-react";
import { createContext, use, useEffect } from "react";

/** Um destino do menu de uma seção. `visible: false` esconde de quem não pode ver ou mudar aquilo. */
export type SectionLink = { title: string; to: string; icon: LucideIcon; visible?: boolean };

/** Um grupo do menu de uma seção (ex.: "Você" e "Empresa" nas configurações). */
export type SectionGroup = { title: string; links: SectionLink[] };

/**
 * Uma seção com menu próprio (as configurações): enquanto a pessoa está nela, a barra lateral do app troca os destinos
 * do app por estes grupos, com um "Voltar" no topo. Assim fica uma barra só e a tela ganha a largura toda.
 */
export type SectionNavigation = {
  title: string;
  /** O começo do caminho da seção (ex.: "/settings"): o "Voltar" leva para a última tela fora dele. */
  root: string;
  groups: SectionGroup[];
};

/** A seção aberta e para onde o "Voltar" leva (a última tela fora dela). */
export type OpenSection = { section: SectionNavigation; backTo: string };

export type SectionState = {
  open: OpenSection | null;
  openSection: (section: SectionNavigation | null) => void;
};

/** Preenchido pelo SectionNavigationProvider, que mora no AppLayout. */
export const SectionContext = createContext<SectionState | null>(null);

/** A seção aberta (para a barra lateral e o cabeçalho), ou nada. */
export function useOpenSection(): OpenSection | null {
  return use(SectionContext)?.open ?? null;
}

/**
 * Abre a seção na barra lateral enquanto o componente estiver na tela. Devolve `false` fora do AppLayout (numa prova
 * ou numa casca sem barra), para quem chama desenhar o próprio menu.
 */
export function useSectionNavigation(section: SectionNavigation): boolean {
  const openSection = use(SectionContext)?.openSection;
  // Os grupos são recriados a cada render; a chave só muda quando muda o que aparece no menu.
  const key = JSON.stringify([
    section.title,
    section.root,
    section.groups.map((group) => [
      group.title,
      group.links.map((link) => [link.title, link.to, link.visible !== false]),
    ]),
  ]);
  useEffect(() => {
    openSection?.(section);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- a chave resume a seção; os ícones não mudam
  }, [key, openSection]);
  useEffect(() => (openSection ? () => openSection(null) : undefined), [openSection]);
  return Boolean(openSection);
}

export function insideSection(href: string, root: string): boolean {
  const pathname = href.split(/[?#]/)[0] ?? href;
  return pathname === root || pathname.startsWith(`${root}/`);
}
