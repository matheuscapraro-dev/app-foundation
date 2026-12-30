import { queryOptions, useMutation, useQuery, useQueryClient, type QueryClient } from "@tanstack/react-query";
import { useRouter } from "@tanstack/react-router";
import { isUnauthenticated } from "@foundation/app-shell/http/errors";
import { identityApi } from "@foundation/app-shell/identity/client";
import type { CurrentUser, Role } from "@foundation/app-shell/identity/types";
import { leaveApp } from "@foundation/app-shell/lib/navigation";
import { notifySuccess } from "@foundation/app-shell/lib/notify";

/** As chaves do cache da identidade, todas debaixo de `["identity"]`. */
export const identityKeys = {
  all: ["identity"] as const,
  me: () => [...identityKeys.all, "me"] as const,
  authOptions: () => [...identityKeys.all, "auth-options"] as const,
  apps: () => [...identityKeys.all, "apps"] as const,
  pendingSignup: () => [...identityKeys.all, "pending-signup"] as const,
  sessions: () => [...identityKeys.all, "sessions"] as const,
  members: () => [...identityKeys.all, "members"] as const,
  team: () => [...identityKeys.all, "team"] as const,
  invitations: () => [...identityKeys.all, "invitations"] as const,
  invitationPreview: (token: string) => [...identityKeys.all, "invitation-preview", token] as const,
};

/** Quem está logado: usuário, empresa e permissões. A sessão em si é um cookie httpOnly. */
export const meOptions = queryOptions({
  queryKey: identityKeys.me(),
  queryFn: ({ signal }) => identityApi.me({ signal }),
});

/** Como se entra neste app: o provedor de identidade e a central da conta dele. Muda só com deploy: não relê. */
export const authOptionsOptions = queryOptions({
  queryKey: identityKeys.authOptions(),
  queryFn: ({ signal }) => identityApi.authOptions({ signal }),
  staleTime: Infinity,
});

/**
 * Os apps do ecossistema que a pessoa pode abrir, para o menu de troca de app. Muda pouco (um acesso
 * dado ou tirado): vale por cinco minutos. É só um menu: a falha não avisa nem tenta de novo, e a API
 * de um app que ainda não tem a rota fica como lista vazia. A última lista fica guardada enquanto a
 * aba estiver aberta: o menu reabre com ela na hora e, se já venceu, atualiza por trás.
 */
export const ecosystemAppsOptions = queryOptions({
  queryKey: identityKeys.apps(),
  queryFn: ({ signal }) => identityApi.apps({ signal }),
  staleTime: 5 * 60_000,
  gcTime: Infinity,
  retry: false,
  meta: { silent: true },
});

export const sessionsOptions = queryOptions({
  queryKey: identityKeys.sessions(),
  queryFn: ({ signal }) => identityApi.sessions({ signal }),
});

export const membersOptions = queryOptions({
  queryKey: identityKeys.members(),
  queryFn: ({ signal }) => identityApi.members({ signal }),
});

/** Quem é da equipe, só com id e nome (para escolher um responsável). */
export const teamOptions = queryOptions({
  queryKey: identityKeys.team(),
  queryFn: ({ signal }) => identityApi.team({ signal }),
});

export const invitationsOptions = queryOptions({
  queryKey: identityKeys.invitations(),
  queryFn: ({ signal }) => identityApi.invitations({ signal }),
});

/**
 * O que a tela do convite mostra antes de aceitar. Na API é um POST (o token vai no corpo, não no
 * endereço), mas aqui é uma leitura como outra qualquer.
 */
export const invitationPreviewOptions = (token: string) =>
  queryOptions({
    queryKey: identityKeys.invitationPreview(token),
    queryFn: ({ signal }) => identityApi.previewInvitation(token, { signal }),
    retry: false,
    staleTime: Infinity,
  });

export const useAuthOptions = () => useQuery({ ...authOptionsOptions, meta: { silent: true } });

export type CentralIdentity = {
  provider: string;
  name: string;
  accountUrl: string | null;
  /** A página inicial do ecossistema, com os apps da pessoa. */
  homeUrl: string | null;
};

/**
 * O provedor de identidade: a chave (para o endereço que começa o login), o nome e a central da conta. Enquanto as
 * opções carregam, `central` é `null` e `isPending` avisa para a tela não piscar.
 */
export function useCentralIdentity(): { isPending: boolean; central: CentralIdentity | null } {
  const options = useAuthOptions();
  const data = options.data;
  return {
    isPending: options.isPending,
    central: data
      ? {
          provider: data.provider,
          name: data.name,
          accountUrl: data.accountUrl ?? null,
          homeUrl: data.homeUrl ?? null,
        }
      : null,
  };
}

/** O usuário logado, ou `null` se não há sessão. Outros erros (rede, servidor) sobem. */
export async function loadMe(queryClient: QueryClient): Promise<CurrentUser | null> {
  try {
    return await queryClient.ensureQueryData(meOptions);
  } catch (error) {
    if (isUnauthenticated(error)) {
      return null;
    }
    throw error;
  }
}

/**
 * Confere com a API se a sessão ainda vale, ignorando o que está em cache. Se ela foi recusada, o
 * cache trata como sessão expirada (leva ao login); outras falhas (rede, servidor) passam em
 * silêncio, porque quem chama já tem a própria nova tentativa.
 */
export async function recheckSession(queryClient: QueryClient): Promise<void> {
  try {
    await queryClient.fetchQuery({ ...meOptions, staleTime: 0, meta: { silent: true } });
  } catch {
    // Tratado pelo cache (sessão recusada) ou sem importância aqui (falha passageira).
  }
}

/**
 * Sai da conta e esvazia o cache: nenhum dado do usuário anterior sobra na memória. Sai também do
 * provedor de identidade, que avisa os outros apps do ecossistema.
 */
export function useLogout() {
  const queryClient = useQueryClient();
  const router = useRouter();
  return useMutation({
    mutationFn: async () => {
      return identityApi.logout();
    },
    onSuccess: async ({ redirectUrl }) => {
      // A API devolve o endereço que encerra a sessão no provedor de identidade. Vai direto, sem mexer no cache:
      // limpá-lo faria a tela reler "quem sou eu", cair no login e voltar ao provedor antes da saída,
      // entrando de novo. A página sai da memória ao navegar.
      if (redirectUrl) {
        leaveApp(redirectUrl);
        return;
      }
      queryClient.clear();
      await router.navigate({ to: "/login" });
    },
  });
}

/**
 * Troca quem está logado (ou em qual empresa) e recarrega a área logada: o cache inteiro é da sessão
 * anterior, então sai, e o roteador relê o "quem sou eu" que as telas usam.
 */
function useEnterSession() {
  const queryClient = useQueryClient();
  const router = useRouter();
  return async (me: CurrentUser, to = "/") => {
    queryClient.clear();
    queryClient.setQueryData(meOptions.queryKey, me);
    await router.invalidate();
    await router.navigate({ to });
  };
}

export const usePendingSignup = () =>
  useQuery({
    queryKey: identityKeys.pendingSignup(),
    queryFn: ({ signal }) => identityApi.pendingSignup({ signal }),
    retry: false,
    meta: { silent: true },
  });

export function useCompleteSignup() {
  const enter = useEnterSession();
  return useMutation({
    mutationFn: ({ companyName }: { companyName: string }) => identityApi.completeSignup(companyName),
    meta: { silent: true },
    onSuccess: (me) => enter(me),
  });
}

export function useSwitchTenant() {
  const enter = useEnterSession();
  return useMutation({
    mutationFn: (tenantId: string) => identityApi.switchTenant(tenantId),
    onSuccess: async (me) => {
      await enter(me);
      notifySuccess(`Você está em ${me.tenant.name}.`);
    },
  });
}

export function useRevokeSession() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => identityApi.revokeSession(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: identityKeys.sessions() });
      notifySuccess("Sessão encerrada.");
    },
  });
}

export function useRevokeOtherSessions() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => identityApi.revokeOtherSessions(),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: identityKeys.sessions() });
      notifySuccess("Você saiu de todos os outros aparelhos.");
    },
  });
}

function useInvalidateTeam() {
  const queryClient = useQueryClient();
  return () => {
    void queryClient.invalidateQueries({ queryKey: identityKeys.members() });
    void queryClient.invalidateQueries({ queryKey: identityKeys.invitations() });
    void queryClient.invalidateQueries({ queryKey: identityKeys.team() });
  };
}

export function useInviteMember() {
  const invalidate = useInvalidateTeam();
  return useMutation({
    mutationFn: ({ email, role }: { email: string; role: Role }) => identityApi.invite(email, role),
    meta: { silent: true },
    onSuccess: invalidate,
  });
}

export function useResendInvitation() {
  const invalidate = useInvalidateTeam();
  return useMutation({
    mutationFn: (id: string) => identityApi.resendInvitation(id),
    onSuccess: () => {
      invalidate();
      notifySuccess("Convite reenviado, com um link novo.");
    },
  });
}

export function useRevokeInvitation() {
  const invalidate = useInvalidateTeam();
  return useMutation({
    mutationFn: (id: string) => identityApi.revokeInvitation(id),
    onSuccess: () => {
      invalidate();
      notifySuccess("Convite cancelado.");
    },
  });
}

export function useChangeMemberRole() {
  const invalidate = useInvalidateTeam();
  return useMutation({
    mutationFn: ({ userId, role }: { userId: string; role: Role }) =>
      identityApi.changeMemberRole(userId, role),
    onSuccess: (member) => {
      invalidate();
      notifySuccess(`${member.name} agora tem outro papel.`);
    },
  });
}

export function useRemoveMember() {
  const invalidate = useInvalidateTeam();
  return useMutation({
    mutationFn: (userId: string) => identityApi.removeMember(userId),
    onSuccess: () => {
      invalidate();
      notifySuccess("Pessoa removida da empresa.");
    },
  });
}

/** Aceitar entra na empresa que convidou: o cache inteiro era de outra sessão (ou de nenhuma). */
export function useAcceptInvitation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (token: string) => identityApi.acceptInvitation(token),
    meta: { silent: true },
    onSuccess: (me) => {
      // Menos o próprio convite: a tela ainda está aberta, e relê-lo agora daria "já usado".
      queryClient.removeQueries({
        predicate: (query) =>
          !(query.queryKey[0] === identityKeys.all[0] && query.queryKey[1] === "invitation-preview"),
      });
      queryClient.setQueryData(meOptions.queryKey, me);
    },
  });
}
