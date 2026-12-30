import { toast } from "sonner";
import { vi } from "vitest";

/**
 * O que o happy-dom não tem e as telas usam (medida de tela, observador de tamanho, rolagem, captura
 * do ponteiro, animações). Chame uma vez no setup das provas.
 */
export function installDomShims(): void {
  if (!window.matchMedia) {
    window.matchMedia = vi.fn((query: string) => ({
      matches: false,
      media: query,
      onchange: null,
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
      addListener: vi.fn(),
      removeListener: vi.fn(),
      dispatchEvent: vi.fn(),
    })) as unknown as typeof window.matchMedia;
  }

  globalThis.ResizeObserver ??= class {
    observe() {}
    unobserve() {}
    disconnect() {}
  } as unknown as typeof ResizeObserver;

  Element.prototype.scrollTo ??= function scrollTo() {};
  Element.prototype.scrollIntoView ??= function scrollIntoView() {};
  Element.prototype.hasPointerCapture ??= () => false;
  Element.prototype.setPointerCapture ??= () => {};
  Element.prototype.releasePointerCapture ??= () => {};
  Element.prototype.getAnimations ??= () => [];
}

const DESKTOP_WIDTH = typeof window === "undefined" ? 1024 : window.innerWidth;

/**
 * Volta o navegador de prova ao começo, depois de cada prova: largura de monitor (uma prova pode
 * encolher para celular com `window.innerWidth = 390`), armazenamento, o cookie da barra lateral, o
 * tema na raiz da página e os avisos do sonner (que guarda estado no módulo).
 */
export function resetBrowserState(): void {
  window.innerWidth = DESKTOP_WIDTH;
  localStorage.clear();
  sessionStorage.clear();
  document.cookie = "sidebar_state=; max-age=0; path=/";
  document.documentElement.className = "";
  document.documentElement.removeAttribute("data-density");
  document.documentElement.removeAttribute("data-theme");
  toast.dismiss();
}

/**
 * O sonner tira o aviso da tela 200 ms depois de fechado (a animação de saída). Espere isto no
 * `afterAll`: sem a espera, o cronômetro dispara depois da página ir embora e quebra a execução.
 */
export const settleToasts = () => new Promise((resolve) => setTimeout(resolve, 250));
