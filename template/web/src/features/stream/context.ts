import { useStream as useShellStream } from "@foundation/app-shell/stream/context";
import type { StreamDispatcher } from "./dispatcher";

/** O contexto e o estado da conexão vêm da casca; o app preenche com o despachante dele (app.tsx). */
export { StreamContext, useStreamState } from "@foundation/app-shell/stream/context";

/** O despachante do app, com os eventos do contrato dele. */
export function useStream(): StreamDispatcher {
  return useShellStream() as StreamDispatcher;
}
