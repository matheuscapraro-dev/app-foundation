import { describe, expect, it } from "vitest";
import { isActivePath, secondaryNavigation, visibleTo } from "./model";

describe("isActivePath", () => {
  it("marca o início só na raiz", () => {
    expect(isActivePath("/", "/")).toBe(true);
    expect(isActivePath("/contacts", "/")).toBe(false);
  });

  it("marca a seção também nas telas internas dela", () => {
    expect(isActivePath("/contacts", "/contacts")).toBe(true);
    expect(isActivePath("/contacts/123", "/contacts")).toBe(true);
    expect(isActivePath("/contacts-archive", "/contacts")).toBe(false);
  });
});

describe("visibleTo", () => {
  it("esconde itens cuja permissão o usuário não tem", () => {
    const withoutTeam = visibleTo(secondaryNavigation, []);
    const withTeam = visibleTo(secondaryNavigation, ["users:manage"]);

    expect(withoutTeam.map((item) => item.title)).toEqual(["Configurações"]);
    expect(withTeam.map((item) => item.title)).toEqual(["Equipe", "Configurações"]);
  });
});
