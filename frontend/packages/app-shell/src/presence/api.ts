// Quem mais está com o registro aberto (Foundation.Realtime, rotas em /api/v1/presence). É passageiro: a
// tela dá sinal de tempos em tempos, e o servidor esquece quem para. Não há histórico de quem olhou o quê.
import { queryOptions } from "@tanstack/react-query";
import { apiRequest } from "@foundation/app-shell/http/client";
import { ApiError } from "@foundation/app-shell/http/errors";

export type RecordPresenceState = {
  /** As outras pessoas (quem pergunta não vem), da que chegou primeiro à última. */
  people: { userId: string; since: string }[];
  /** Em quantos segundos dar o próximo sinal. */
  refreshSeconds: number;
};

const pathOf = (type: string, id: string) =>
  `/api/v1/presence/${encodeURIComponent(type)}/${encodeURIComponent(id)}`;

export const presenceOptions = (type: string, id: string) =>
  queryOptions({
    queryKey: ["presence", type, id] as const,
    queryFn: ({ signal }) => apiRequest<RecordPresenceState>("PUT", pathOf(type, id), { signal }),
    // Perguntar é dar sinal: com a aba escondida os sinais param e a pessoa sai sozinha.
    refetchInterval: ({ state }) =>
      state.error instanceof ApiError && state.error.status === 404
        ? false
        : (state.data?.refreshSeconds ?? 20) * 1000,
    refetchOnWindowFocus: "always",
    staleTime: 0,
    gcTime: 0,
    retry: false,
    // Uma ajuda, nunca um erro na cara de quem trabalha.
    meta: { silent: true },
  });

/** Diz que a pessoa fechou o registro. Se não chegar, o servidor a esquece em um minuto. */
export function leaveRecord(type: string, id: string): void {
  void apiRequest<void>("DELETE", pathOf(type, id)).catch(() => undefined);
}
