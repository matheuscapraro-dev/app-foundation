import type { Role } from "@foundation/app-shell/identity/types";

/**
 * O que cada papel faz no app, para quem convida escolher sem decorar a tabela de permissões. Muda
 * junto com `Permissions` da API. A tela da equipe (e o resto dela) vem de `@foundation/app-shell`.
 */
export const ROLE_DESCRIPTIONS: Record<Role, string> = {
  Owner: "Tudo, inclusive gerenciar outros donos.",
  Admin: "Tudo, menos mexer em donos.",
  Manager: "Usa o app e acompanha a equipe.",
  Agent: "Usa o app.",
};
