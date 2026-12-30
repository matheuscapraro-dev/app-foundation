/**
 * Espelha `Permissions` do domínio da API. A lista de cada usuário vem em `/auth/me`. O resto da
 * sessão (quem está logado, papéis, entrar e sair) vem de `@foundation/app-shell`.
 */
export const Permission = {
  AppUse: "app:use",
  UsersManage: "users:manage",
  SettingsManage: "settings:manage",
  /** Ver a auditoria: quem mudou, quando e o quê, com os valores de antes (o gestor e quem administra). */
  AuditRead: "audit:read",
} as const;
