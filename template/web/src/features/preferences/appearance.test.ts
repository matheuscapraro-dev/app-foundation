import { afterEach, describe, expect, it, vi } from "vitest";
import { applyAppearance, resolveTheme, revealAppearanceFrom } from "./appearance";
import { PREFERENCES_KEY, readPreferences } from "./preferences";

describe("resolveTheme", () => {
  it("segue o sistema só quando a preferência é 'system'", () => {
    expect(resolveTheme("system", true)).toBe("dark");
    expect(resolveTheme("system", false)).toBe("light");
    expect(resolveTheme("light", true)).toBe("light");
    expect(resolveTheme("dark", false)).toBe("dark");
  });
});

describe("applyAppearance", () => {
  afterEach(() => {
    applyAppearance("light", "comfortable");
  });

  it("marca tema e densidade no <html>, que é o que os tokens leem", () => {
    applyAppearance("dark", "compact");

    expect(document.documentElement).toHaveClass("dark");
    expect(document.documentElement.style.colorScheme).toBe("dark");
    expect(document.documentElement).toHaveAttribute("data-density", "compact");

    applyAppearance("light", "comfortable");

    expect(document.documentElement).not.toHaveClass("dark");
    expect(document.documentElement.style.colorScheme).toBe("light");
    expect(document.documentElement).not.toHaveAttribute("data-density");
  });

  it("marca a paleta no <html> e troca o ícone da aba; a padrão não deixa marca", () => {
    const icon = document.createElement("link");
    icon.rel = "icon";
    icon.href = "/icon.svg";
    document.head.appendChild(icon);

    applyAppearance("dark", "comfortable", "foundation");

    expect(document.documentElement).toHaveAttribute("data-theme", "foundation");
    expect(icon.getAttribute("href")).toBe("/icon-foundation.svg");

    applyAppearance("dark", "comfortable", "default");

    expect(document.documentElement).not.toHaveAttribute("data-theme");
    expect(icon.getAttribute("href")).toBe("/icon.svg");
    icon.remove();
  });
});

describe("applyAppearance com revelação em círculo", () => {
  const root = document.documentElement;
  const button = document.createElement("button");

  // O navegador das provas não tem View Transitions: um de mentira, que aplica na hora.
  const startViewTransition = vi.fn((update: () => void) => {
    update();
    return { finished: Promise.resolve() } as unknown as ViewTransition;
  });

  afterEach(() => {
    applyAppearance("light", "comfortable");
    Reflect.deleteProperty(document, "startViewTransition");
    startViewTransition.mockClear();
  });

  it("abre o tema novo a partir do botão e limpa o rastro quando termina", async () => {
    document.startViewTransition = startViewTransition;
    button.getBoundingClientRect = () => ({ left: 100, top: 20, width: 40, height: 20 }) as DOMRect;

    revealAppearanceFrom(button);
    applyAppearance("dark", "comfortable");

    expect(startViewTransition).toHaveBeenCalledOnce();
    expect(root).toHaveClass("dark");
    expect(root.style.getPropertyValue("--reveal-x")).toBe("120px");
    expect(root.style.getPropertyValue("--reveal-y")).toBe("30px");
    expect(root.style.getPropertyValue("--reveal-r")).toMatch(/^\d+px$/);

    await Promise.resolve();
    expect(root).not.toHaveAttribute("data-view-transition");
    expect(root.style.getPropertyValue("--reveal-x")).toBe("");
  });

  it("só a densidade mudando não abre círculo; e sem a API nem tenta", () => {
    document.startViewTransition = startViewTransition;
    revealAppearanceFrom(button);
    applyAppearance("light", "compact");
    expect(startViewTransition).not.toHaveBeenCalled();
    expect(root).toHaveAttribute("data-density", "compact");

    Reflect.deleteProperty(document, "startViewTransition");
    revealAppearanceFrom(button);
    applyAppearance("dark", "compact");
    expect(root).toHaveClass("dark");
    expect(root).not.toHaveAttribute("data-view-transition");
  });

  it("a origem vale para uma troca só", () => {
    document.startViewTransition = startViewTransition;
    revealAppearanceFrom(button);
    applyAppearance("dark", "comfortable");
    applyAppearance("light", "comfortable");
    expect(startViewTransition).toHaveBeenCalledOnce();
  });
});

describe("readPreferences", () => {
  it("sem nada guardado, usa o padrão", () => {
    expect(readPreferences()).toEqual({
      theme: "light",
      density: "comfortable",
      palette: "foundation",
    });
  });

  it("aproveita o que é válido e troca o resto pelo padrão", () => {
    localStorage.setItem(PREFERENCES_KEY, JSON.stringify({ theme: "dark", density: 42 }));

    expect(readPreferences()).toEqual({
      theme: "dark",
      palette: "foundation",
      density: "comfortable",
    });
  });

  it("lembra a paleta escolhida e troca uma que não existe pela padrão", () => {
    localStorage.setItem(PREFERENCES_KEY, JSON.stringify({ v: 2, palette: "default" }));
    expect(readPreferences().palette).toBe("default");

    localStorage.setItem(PREFERENCES_KEY, JSON.stringify({ v: 2, palette: "acme" }));
    expect(readPreferences().palette).toBe("foundation");
  });

  it("conteúdo que nem é JSON não quebra o app", () => {
    localStorage.setItem(PREFERENCES_KEY, "{oops");

    expect(readPreferences()).toEqual({
      theme: "light",
      density: "comfortable",
      palette: "foundation",
    });
  });
});
