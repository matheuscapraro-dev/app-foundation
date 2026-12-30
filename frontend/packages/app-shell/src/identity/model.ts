import { z } from "zod";
import type { Role } from "@foundation/app-shell/identity/types";

export const ROLE_LABELS: Record<Role, string> = {
  Owner: "Dono",
  Admin: "Administrador",
  Manager: "Gestor",
  Agent: "Atendente",
};

/**
 * O que cada papel faz, para quem convida escolher sem decorar a tabela de permissões. O texto padrão
 * é genérico; o app troca pelo dele (`roleDescriptions` na tela da equipe) quando quiser ser exato.
 */
export const ROLE_DESCRIPTIONS: Record<Role, string> = {
  Owner: "Tudo, inclusive gerenciar outros donos.",
  Admin: "Tudo, menos mexer em donos.",
  Manager: "O trabalho da equipe toda.",
  Agent: "O próprio trabalho do dia a dia.",
};

const ALL_ROLES: Role[] = ["Owner", "Admin", "Manager", "Agent"];

/**
 * Papéis que quem está logado pode dar ou mudar. Espelha `Membership.CanManage` da plataforma: o dono
 * mexe em todos; o administrador, em todos menos donos. A API confere de novo.
 */
export function manageableRoles(actor: Role): Role[] {
  switch (actor) {
    case "Owner":
      return ALL_ROLES;
    case "Admin":
      return ALL_ROLES.filter((role) => role !== "Owner");
    default:
      return [];
  }
}

export const canManage = (actor: Role, target: Role): boolean => manageableRoles(actor).includes(target);

export const roleOptions = (roles: Role[]) =>
  roles.map((role) => ({ value: role, label: ROLE_LABELS[role] }));

// Os limites espelham os do domínio da plataforma. A API valida de novo; aqui é para avisar antes.
export const email = z.email("Informe um e-mail válido.").max(320, "E-mail longo demais.");

export const companyName = z
  .string()
  .trim()
  .min(1, "Informe o nome da empresa.")
  .max(200, "Use no máximo 200 caracteres.");

export const finishSignupSchema = z.object({ companyName });

export const inviteSchema = z.object({
  email,
  role: z.enum(["Owner", "Admin", "Manager", "Agent"], "Escolha um papel."),
});

export type InviteValues = z.infer<typeof inviteSchema>;

/** Como a pessoa entrou numa sessão. As antigas (senha, Google, Microsoft direto) continuam legíveis. */
export const AUTH_METHOD_LABELS: Record<string, string> = {
  foundation: "provedor de identidade",
  password: "Senha",
  google: "Google",
  microsoft: "Microsoft",
};

export const authMethodLabel = (method: string): string => AUTH_METHOD_LABELS[method] ?? method;

/**
 * Mensagens dos erros que voltam no endereço (`?error=`) depois do login pelo provedor de identidade: a API manda
 * o navegador de volta com o código, sem texto. Códigos que chegam por chamada à API já trazem a
 * mensagem dela.
 */
const REDIRECT_ERROR_MESSAGES: Record<string, string> = {
  "auth.external_failed": "Não foi possível concluir o login. Tente de novo.",
  "auth.external_cancelled": "O login foi cancelado.",
  "auth.external_email_missing":
    "O provedor de identidade não informou seu e-mail. Peça um convite a quem administra a sua empresa.",
  "auth.link_required":
    "Já existe uma conta com este e-mail. Confirme o e-mail no provedor de identidade (Minha conta) e entre de novo.",
  "auth.signup_disabled":
    "Não encontramos uma conta para este acesso, e o cadastro de novas empresas está fechado. Peça um convite a quem administra a sua empresa.",
  "auth.no_membership":
    "Sua conta não está ligada a nenhuma empresa. Peça um convite a quem administra a sua empresa.",
  "auth.account_disabled": "Esta conta está desativada. Fale com quem administra a sua empresa.",
  "auth.provider_unavailable": "Este tipo de login não está disponível.",
  "auth.not_authenticated": "Entre na sua conta para continuar.",
  "auth.provider_already_linked":
    "Seu e-mail já está ligado a outra conta do provedor de identidade. Fale com quem administra a sua empresa.",
  "auth.signup_expired": "O tempo para concluir o cadastro acabou. Comece de novo.",
  "invitation.invalid":
    "Este convite é inválido, já foi usado ou expirou. Peça um novo a quem convidou você.",
};

export const redirectErrorMessage = (code: string | undefined): string | undefined =>
  code ? (REDIRECT_ERROR_MESSAGES[code] ?? REDIRECT_ERROR_MESSAGES["auth.external_failed"]) : undefined;

/** Busca dos endereços que recebem a volta do login externo (`?error=código`). */
export const errorSearchSchema = z.object({ error: z.string().max(100).optional().catch(undefined) });

/** Busca do endereço aberto pelo link do convite (`?token=`). */
export const tokenSearchSchema = z.object({
  token: z.string().max(200).optional().catch(undefined),
  error: z.string().max(100).optional().catch(undefined),
});

/** Busca do login: para onde voltar, por que se chegou aqui e o erro que voltou do provedor. */
export const loginSearchSchema = z.object({
  redirect: z.string().max(2000).optional().catch(undefined),
  reason: z.enum(["expired", "signed_out"]).optional().catch(undefined),
  error: z.string().max(100).optional().catch(undefined),
});

export type LoginSearch = z.infer<typeof loginSearchSchema>;

/**
 * Valida o destino de um redirecionamento vindo da URL (`?redirect=`). Só aceita caminhos internos;
 * qualquer outra coisa (outro site, `//evil.com`, `javascript:`) cai no padrão. Sem isso, um link de
 * login poderia mandar a pessoa para um site malicioso depois de autenticar.
 */
export function safeRedirectPath(target: string | null | undefined, fallback = "/"): string {
  if (!target || !target.startsWith("/") || target.startsWith("//") || target.includes("\\")) {
    return fallback;
  }

  try {
    const url = new URL(target, "http://internal.invalid");
    return url.host === "internal.invalid" ? url.pathname + url.search + url.hash : fallback;
  } catch {
    return fallback;
  }
}

/**
 * "Chrome no Windows", a partir do user agent de uma sessão, para a pessoa reconhecer o aparelho.
 * A ordem importa: o Edge também diz "Chrome", e o Chrome também diz "Safari".
 */
export function describeDevice(userAgent: string | null | undefined): string {
  if (!userAgent) {
    return "Aparelho desconhecido";
  }

  const browser = [
    [/Edg\//, "Edge"],
    [/OPR\//, "Opera"],
    [/Firefox\//, "Firefox"],
    [/Chrome\//, "Chrome"],
    [/Safari\//, "Safari"],
  ] as const satisfies readonly (readonly [RegExp, string])[];
  const system = [
    [/Android/, "Android"],
    [/iPhone|iPad/, "iOS"],
    [/Windows/, "Windows"],
    [/Mac OS X|Macintosh/, "macOS"],
    [/Linux/, "Linux"],
  ] as const satisfies readonly (readonly [RegExp, string])[];

  const name = browser.find(([pattern]) => pattern.test(userAgent))?.[1] ?? "Navegador";
  const os = system.find(([pattern]) => pattern.test(userAgent))?.[1];
  return os ? `${name} no ${os}` : name;
}
