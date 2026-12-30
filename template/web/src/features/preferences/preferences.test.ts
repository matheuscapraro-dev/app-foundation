import { afterEach, describe, expect, it } from "vitest";
import { PREFERENCES_KEY, PREFERENCES_VERSION, readPreferences } from "./preferences";

describe("readPreferences", () => {
  afterEach(() => localStorage.clear());

  it("usa a Foundation no claro quando não há nada gravado", () => {
    expect(readPreferences()).toMatchObject({ palette: "foundation", theme: "light" });
  });

  it("troca o seguir o sistema gravado antes do claro virar padrão, mantendo a paleta da versão 2", () => {
    localStorage.setItem(PREFERENCES_KEY, JSON.stringify({ v: 2, theme: "system", palette: "default" }));
    expect(readPreferences()).toMatchObject({ theme: "light", palette: "default" });
  });

  it("mantém o escuro escolhido numa versão antiga", () => {
    localStorage.setItem(PREFERENCES_KEY, JSON.stringify({ v: 2, theme: "dark" }));
    expect(readPreferences().theme).toBe("dark");
  });

  it("respeita o seguir o sistema escolhido na versão atual", () => {
    localStorage.setItem(PREFERENCES_KEY, JSON.stringify({ v: PREFERENCES_VERSION, theme: "system" }));
    expect(readPreferences().theme).toBe("system");
  });

  it("descarta a paleta gravada antes da Foundation virar padrão, mantendo o resto", () => {
    localStorage.setItem(PREFERENCES_KEY, JSON.stringify({ theme: "dark", palette: "default" }));
    expect(readPreferences()).toMatchObject({ theme: "dark", palette: "foundation" });
  });

  it("respeita a paleta escolhida na versão atual", () => {
    localStorage.setItem(PREFERENCES_KEY, JSON.stringify({ v: PREFERENCES_VERSION, palette: "default" }));
    expect(readPreferences().palette).toBe("default");
  });
});
