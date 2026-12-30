import { http, HttpResponse } from "msw";
import type { HelpStateValue, SetupStep } from "@foundation/app-shell/help/api";
import type { SavedView } from "@foundation/app-shell/views/api";
import { fieldError, noContent, problem, unauthenticated } from "@foundation/testing/api";

/**
 * O estado da ajuda e das visões salvas na API de mentira. O app passa o objeto de estado dele (com
 * estes campos), para as provas seguirem mudando `backend.setupSteps` e `backend.me = null` como sempre.
 */
export interface HelpState {
  /** `null` = sem sessão (as rotas respondem 401). */
  me: unknown;
  setupSteps: SetupStep[];
  helpState: HelpStateValue;
}

export interface ViewsState {
  me: unknown;
  savedViews: SavedView[];
  /** Quem está logado cuida das visões da equipe. */
  canManageSharedViews?: boolean;
}

/** As rotas da ajuda da plataforma (`MapFoundationHelp`): os primeiros passos e o estado da ajuda. */
export function helpHandlers(state: HelpState) {
  return [
    http.get("*/api/v1/help/setup", () => {
      if (!state.me) return unauthenticated();
      const steps = state.setupSteps.filter((step) => step.scope === "Company" || step.canDo);
      return HttpResponse.json({
        steps,
        done: steps.filter((step) => step.done).length,
        total: steps.length,
      });
    }),

    http.get("*/api/v1/help/state", () =>
      state.me ? HttpResponse.json(state.helpState) : unauthenticated(),
    ),

    http.put("*/api/v1/help/state", async ({ request }) => {
      if (!state.me) return unauthenticated();
      const body = (await request.json()) as { dismissSetupCard?: boolean; lastSeenNews?: string };
      state.helpState = {
        setupCardDismissed: state.helpState.setupCardDismissed || body.dismissSetupCard === true,
        lastSeenNews:
          body.lastSeenNews &&
          (!state.helpState.lastSeenNews || body.lastSeenNews > state.helpState.lastSeenNews)
            ? body.lastSeenNews
            : state.helpState.lastSeenNews,
      };
      return HttpResponse.json(state.helpState);
    }),
  ];
}

/** As rotas das visões salvas da plataforma (`MapFoundationViews`). */
export function viewHandlers(state: ViewsState) {
  const forbidden = () =>
    problem(
      403,
      "views.sharing_not_allowed",
      "Só quem cuida das visões da equipe cria ou muda uma visão da equipe.",
    );
  const find = (id: unknown) => state.savedViews.find((view) => view.id === id && (view.shared || view.mine));

  return [
    http.get("*/api/v1/saved-views", ({ request }) => {
      if (!state.me) return unauthenticated();
      const board = new URL(request.url).searchParams.get("board");
      return HttpResponse.json(
        state.savedViews
          .filter((view) => view.board === board && (view.shared || view.mine))
          .sort((a, b) => Number(b.shared) - Number(a.shared) || a.name.localeCompare(b.name, "pt-BR")),
      );
    }),

    http.post("*/api/v1/saved-views", async ({ request }) => {
      if (!state.me) return unauthenticated();
      const body = (await request.json()) as Omit<SavedView, "id" | "mine">;
      if (!body.name.trim()) return fieldError("name", "Dê um nome de até 60 caracteres.");
      if (body.shared && !state.canManageSharedViews) return forbidden();
      const view: SavedView = {
        ...body,
        id: crypto.randomUUID(),
        query: body.query.replace(/^\?/, ""),
        mine: !body.shared,
      };
      state.savedViews.push(view);
      return HttpResponse.json(view);
    }),

    http.put("*/api/v1/saved-views/:id", async ({ params, request }) => {
      if (!state.me) return unauthenticated();
      const view = find(params.id);
      if (!view) return problem(404, "views.not_found", "Visão não encontrada.");
      if (view.shared && !state.canManageSharedViews) return forbidden();
      Object.assign(view, (await request.json()) as Pick<SavedView, "name" | "query">);
      return HttpResponse.json(view);
    }),

    http.delete("*/api/v1/saved-views/:id", ({ params }) => {
      if (!state.me) return unauthenticated();
      const view = find(params.id);
      if (!view) return problem(404, "views.not_found", "Visão não encontrada.");
      if (view.shared && !state.canManageSharedViews) return forbidden();
      state.savedViews = state.savedViews.filter((candidate) => candidate !== view);
      return noContent();
    }),
  ];
}
