import { describe, expect, it } from "vitest";
import { canManage, describeDevice, manageableRoles, redirectErrorMessage, safeRedirectPath } from "./model";

describe("safeRedirectPath", () => {
  it.each([
    ["/negocios?aba=2#nota", "/negocios?aba=2#nota"],
    ["//site-malicioso.example", "/"],
    ["https://site-malicioso.example", "/"],
    ["javascript:alert(1)", "/"],
    ["/\\site-malicioso.example", "/"],
    [undefined, "/"],
  ])("%s vira %s", (target, expected) => {
    expect(safeRedirectPath(target)).toBe(expected);
  });
});

describe("papéis", () => {
  it("o dono mexe em todos, o administrador em todos menos donos, os outros em ninguém", () => {
    expect(manageableRoles("Owner")).toEqual(["Owner", "Admin", "Manager", "Agent"]);
    expect(manageableRoles("Admin")).toEqual(["Admin", "Manager", "Agent"]);
    expect(manageableRoles("Agent")).toEqual([]);
    expect(canManage("Admin", "Owner")).toBe(false);
  });
});

describe("textos", () => {
  it("o aparelho da sessão e os erros que voltam do provedor", () => {
    expect(describeDevice("Mozilla/5.0 (Windows NT 10.0) Chrome/130.0 Safari/537.36 Edg/130.0")).toBe(
      "Edge no Windows",
    );
    expect(describeDevice(null)).toBe("Aparelho desconhecido");
    expect(redirectErrorMessage("auth.external_cancelled")).toBe("O login foi cancelado.");
    expect(redirectErrorMessage("codigo.desconhecido")).toBe(
      "Não foi possível concluir o login. Tente de novo.",
    );
    expect(redirectErrorMessage(undefined)).toBeUndefined();
  });
});
