import { createContext, use } from "react";
import type { CurrentUser } from "@foundation/app-shell/identity/types";

/** O usuário logado, disponível para toda a área logada. Quem preenche é a casca do app. */
export const MeContext = createContext<CurrentUser | null>(null);

/** O usuário logado. Só dentro da área logada, onde o roteador já garantiu que ele existe. */
export function useMe(): CurrentUser {
  const me = use(MeContext);
  if (!me) {
    throw new Error("useMe só pode ser usado dentro da área logada.");
  }
  return me;
}

/**
 * Diz se o usuário tem uma permissão (ex.: "contacts:write"). Serve para esconder o que a pessoa não
 * pode fazer; quem de fato autoriza é sempre a API.
 */
export function useCan(permission: string): boolean {
  return useMe().permissions.includes(permission);
}
