// O contrato dos eventos do stream: espelha os eventos que a API publica (`IRealtimePublisher`, nas
// constantes de evento da Application) e os payloads deles. Um evento novo no backend entra aqui com o
// esquema dele; a feature que reage a ele diz o que fazer (um `reactTo...Events`, ligado em create-app.ts).
import {
  defineStreamContract,
  type StreamEventFrom,
  type StreamEventOf as ShellEventOf,
} from "@foundation/app-shell/stream/contract";
import { labelStreamSchemas } from "@foundation/app-shell/labels/stream";
import { noteStreamSchemas } from "@foundation/app-shell/notes/stream";
import { notificationStreamSchemas } from "@foundation/app-shell/notifications/stream";

const schemas = {
  // Os avisos (sino, central) são da plataforma: os nomes vêm da casca.
  ...notificationStreamSchemas,
  // As notas (com menções e arquivos) também são da plataforma.
  ...noteStreamSchemas,
  // O catálogo de etiquetas mudou (da plataforma).
  ...labelStreamSchemas,
} as const;

/** O contrato que o despachante da casca usa: os nomes escutados e a validação de cada evento. */
export const streamContract = defineStreamContract(schemas);

export type StreamEventType = keyof typeof schemas;

export type StreamEvent = StreamEventFrom<typeof schemas>;

export type StreamEventOf<Type extends StreamEventType> = ShellEventOf<StreamEvent, Type>;
