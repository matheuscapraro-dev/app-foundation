// Leva as preferências para a tela: classe `dark`, `data-theme` (paleta) e `data-density` no <html>,
// e o ícone da aba da paleta. Os tokens fazem o
// resto. Mesma regra do public/theme-init.js, que roda antes do app para a página não piscar.
import { useStore } from "@tanstack/react-store";
import { useSyncExternalStore } from "react";
import type { Density, Palette } from "@foundation/tokens";
import { iconPath } from "@/lib/brand";
import { preferences, type Theme } from "./preferences";

export type ResolvedTheme = "light" | "dark";

const DARK_QUERY = "(prefers-color-scheme: dark)";
const REDUCED_MOTION_QUERY = "(prefers-reduced-motion: reduce)";

export function resolveTheme(theme: Theme, systemPrefersDark: boolean): ResolvedTheme {
  return theme === "system" ? (systemPrefersDark ? "dark" : "light") : theme;
}

function subscribeToSystemTheme(onChange: () => void) {
  const media = window.matchMedia(DARK_QUERY);
  media.addEventListener("change", onChange);
  return () => media.removeEventListener("change", onChange);
}

/** O tema efetivamente em uso agora, considerando "seguir o sistema". */
export function useResolvedTheme(): ResolvedTheme {
  const theme = useStore(preferences, (state) => state.theme);
  const systemPrefersDark = useSyncExternalStore(
    subscribeToSystemTheme,
    () => window.matchMedia(DARK_QUERY).matches,
    () => false,
  );
  return resolveTheme(theme, systemPrefersDark);
}

type Point = { x: number; y: number };

let revealOrigin: Point | null = null;

/**
 * Chame antes de trocar o tema ou a paleta, com o botão ou a opção que a pessoa escolheu: a
 * aparência nova se abre em círculo a partir dali (View Transitions; o desenho está em
 * globals.css). Sem isso, ou em navegador sem a API, ou para quem pediu menos movimento, a troca
 * é seca. Vale para a próxima aplicação só; densidade não abre círculo nenhum.
 */
export function revealAppearanceFrom(element: Element | null | undefined): void {
  const rect = element?.getBoundingClientRect();
  revealOrigin = rect ? { x: rect.left + rect.width / 2, y: rect.top + rect.height / 2 } : null;
}

function canReveal(): boolean {
  return (
    typeof document.startViewTransition === "function" && !window.matchMedia(REDUCED_MOTION_QUERY).matches
  );
}

/** O raio que cobre a tela inteira a partir do ponto: até o canto mais distante. */
function coveringRadius({ x, y }: Point): number {
  return Math.hypot(Math.max(x, window.innerWidth - x), Math.max(y, window.innerHeight - y));
}

export function applyAppearance(theme: ResolvedTheme, density: Density, palette: Palette = "default"): void {
  const root = document.documentElement;
  const themeChanged =
    root.classList.contains("dark") !== (theme === "dark") ||
    (root.getAttribute("data-theme") ?? "default") !== palette;
  const origin = revealOrigin;
  revealOrigin = null;

  const apply = () => {
    // Troca de tema sem animar cada borda e fundo da tela.
    const freeze = themeChanged ? document.createElement("style") : null;
    if (freeze) {
      freeze.appendChild(document.createTextNode("*,*::before,*::after{transition:none!important}"));
      document.head.appendChild(freeze);
    }

    root.classList.toggle("dark", theme === "dark");
    root.style.colorScheme = theme;
    if (palette === "default") {
      root.removeAttribute("data-theme");
    } else {
      root.setAttribute("data-theme", palette);
    }
    document.querySelector<HTMLLinkElement>('link[rel="icon"]')?.setAttribute("href", iconPath(palette));
    if (density === "compact") {
      root.setAttribute("data-density", "compact");
    } else {
      root.removeAttribute("data-density");
    }

    if (freeze) {
      // Força o navegador a aplicar o estilo antes de liberar as transições de novo.
      void window.getComputedStyle(document.body).opacity;
      setTimeout(() => freeze.remove(), 1);
    }
  };

  if (!themeChanged || !origin || !canReveal()) {
    apply();
    return;
  }

  // A aparência antiga fica parada por baixo; a nova se abre em círculo a partir do ponto.
  root.style.setProperty("--reveal-x", `${origin.x}px`);
  root.style.setProperty("--reveal-y", `${origin.y}px`);
  root.style.setProperty("--reveal-r", `${Math.ceil(coveringRadius(origin))}px`);
  root.setAttribute("data-view-transition", "theme");
  const transition = document.startViewTransition(apply);
  void transition.finished.finally(() => {
    root.removeAttribute("data-view-transition");
    for (const name of ["--reveal-x", "--reveal-y", "--reveal-r"]) {
      root.style.removeProperty(name);
    }
  });
}
