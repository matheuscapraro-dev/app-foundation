// O stream de mentira das provas vem do kit da plataforma (@foundation/testing/stream), com os
// eventos do contrato do app.
import { createFakeStream as createShellFakeStream } from "@foundation/testing/stream";
import type { StreamEvent } from "@/features/stream/contract";

export const createFakeStream = (options?: { autoOpen?: boolean }) =>
  createShellFakeStream<StreamEvent>(options);

export type FakeStream = ReturnType<typeof createFakeStream>;
