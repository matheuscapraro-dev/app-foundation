import { describe, expect, it } from "vitest";
import { mainNavigation } from "@/features/navigation/model";
import { MOBILE_TAB_ORDER, viewTransitionTypes } from "./view-transition";

const location = (pathname: string, index: number) =>
  ({ pathname, state: { __TSR_index: index } }) as unknown as Parameters<
    typeof viewTransitionTypes
  >[0]["toLocation"];

const change = (from: ReturnType<typeof location> | undefined, to: ReturnType<typeof location>) => ({
  fromLocation: from,
  toLocation: to,
  pathChanged: from?.pathname !== to.pathname,
  hrefChanged: true,
  hashChanged: false,
});

describe("viewTransitionTypes", () => {
  it("a ordem da barra de baixo é a mesma da navegação (repetida para o login não baixar os ícones)", () => {
    expect([...MOBILE_TAB_ORDER]).toEqual(mainNavigation.map((item) => item.to));
  });

  it("ir a outra tela avança; voltar no histórico volta", () => {
    expect(viewTransitionTypes(change(location("/", 0), location("/team", 1)))).toEqual(["forward"]);
    expect(viewTransitionTypes(change(location("/team", 1), location("/", 0)))).toEqual(["back"]);
  });

  it("mudar só a busca ou o hash na mesma tela não anima", () => {
    expect(viewTransitionTypes(change(location("/team", 1), location("/team", 2)))).toBe(false);
  });

  it("sem tela anterior (primeira carga), conta como avançar", () => {
    expect(viewTransitionTypes(change(undefined, location("/", 0)))).toEqual(["forward"]);
  });

  it("no celular, fora da barra de baixo (ou no monitor), vale subir e descer", () => {
    expect(viewTransitionTypes(change(location("/", 0), location("/settings", 1)), true)).toEqual([
      "forward",
    ]);
    expect(viewTransitionTypes(change(location("/", 0), location("/team", 1)), false)).toEqual(["forward"]);
  });
});
