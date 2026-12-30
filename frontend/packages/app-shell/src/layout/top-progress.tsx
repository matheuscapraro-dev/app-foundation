import { useIsFetching } from "@tanstack/react-query";
import { useRouterState } from "@tanstack/react-router";
import { useEffect, useState } from "react";

/** Uma espera mais curta que isto ninguém nota; acender e apagar só piscaria. */
const SHOW_AFTER_MS = 150;
/** O tempo de a barra completar e sumir depois que o dado chegou. */
const DONE_FOR_MS = 460;

type State = "idle" | "loading" | "done";

/**
 * A linha fina embaixo do cabeçalho que diz "estou carregando": anda enquanto uma tela ou um dado que
 * ainda não apareceu está a caminho, completa e some quando chega. Releitura em segundo plano (tempo
 * real, voltar à aba) não acende: a tela já tem o dado. O desenho está em `shell.css`.
 */
export function TopProgress() {
  const routing = useRouterState({ select: (state) => state.status === "pending" });
  const loadingFresh = useIsFetching({ predicate: (query) => query.state.data === undefined }) > 0;
  const busy = routing || loadingFresh;
  const [state, setState] = useState<State>("idle");

  useEffect(() => {
    if (busy) {
      const timer = setTimeout(() => setState("loading"), SHOW_AFTER_MS);
      return () => clearTimeout(timer);
    }
    // Ficou livre: se a barra estava andando, completa; depois some. (Pelo relógio, e não na hora,
    // para a troca de estado não disparar outro render dentro deste efeito.)
    const complete = setTimeout(() => setState((current) => (current === "loading" ? "done" : current)), 0);
    const hide = setTimeout(() => setState("idle"), DONE_FOR_MS);
    return () => {
      clearTimeout(complete);
      clearTimeout(hide);
    };
  }, [busy]);

  return (
    <div aria-hidden="true" className="pointer-events-none absolute inset-x-0 bottom-0 h-0.5 overflow-hidden">
      <div data-slot="top-progress" data-state={state} className="h-full w-full origin-left bg-primary" />
    </div>
  );
}
