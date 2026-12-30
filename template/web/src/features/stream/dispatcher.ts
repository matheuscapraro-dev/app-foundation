// O despachante do stream vem da casca (@foundation/app-shell/stream): cada evento uma vez só, recarga
// quando a posição não dá para retomar e o aviso de sem conexão. Aqui ele só ganha o contrato do app.
import type { QueryClient } from "@tanstack/react-query";
import {
  StreamDispatcher as ShellStreamDispatcher,
  type StreamDispatcherOptions,
} from "@foundation/app-shell/stream/dispatcher";
import type { OpenStream } from "@foundation/app-shell/stream/transport";
import { streamContract, type StreamEvent } from "./contract";

export {
  OFFLINE_NOTICE_DELAY_MS,
  type StreamDispatcherOptions,
  type StreamState,
} from "@foundation/app-shell/stream/dispatcher";

export class StreamDispatcher extends ShellStreamDispatcher<StreamEvent> {
  constructor(queryClient: QueryClient, open: OpenStream, options: StreamDispatcherOptions = {}) {
    super(queryClient, streamContract, open, options);
  }
}
