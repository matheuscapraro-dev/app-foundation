import { http, HttpResponse } from "msw";
import type { RecordPresenceState } from "@foundation/app-shell/presence/api";
import { noContent, unauthenticated } from "@foundation/testing/api";

/** Quem mais está com um registro aberto, na API de mentira. Sem `presentUserIds`, a pessoa está sozinha. */
export interface PresenceState {
  /** `null` = sem sessão (as rotas respondem 401). */
  me: unknown;
  /** Os ids de quem está em qualquer registro que a tela abrir. */
  presentUserIds?: readonly string[];
}

/** As rotas da presença da plataforma (`MapFoundationPresence`): dar sinal e sair. */
export function presenceHandlers(state: PresenceState) {
  return [
    http.put("*/api/v1/presence/:type/:id", () =>
      state.me
        ? HttpResponse.json({
            people: (state.presentUserIds ?? []).map((userId) => ({ userId, since: "2026-12-29T10:00:00Z" })),
            refreshSeconds: 20,
          } satisfies RecordPresenceState)
        : unauthenticated(),
    ),
    http.delete("*/api/v1/presence/:type/:id", () => (state.me ? noContent() : unauthenticated())),
  ];
}
