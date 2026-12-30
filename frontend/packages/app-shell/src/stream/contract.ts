// O contrato dos eventos do stream de um app: o nome de cada evento e o esquema do conteúdo dele,
// espelhando a lista do backend. O app declara a dele com `defineStreamContract`; o despachante só
// entrega o que o contrato reconhece.
import type { z } from "zod";
import type { RawStreamEvent } from "@foundation/app-shell/stream/transport";

type Schemas = Record<string, z.ZodType>;

/** Um evento validado: o nome, a posição e o conteúdo com o tipo do esquema. */
export type StreamEventFrom<S extends Schemas> = {
  [Type in keyof S & string]: { type: Type; seq: number; data: z.infer<S[Type]> };
}[keyof S & string];

export type StreamContract<Event extends AnyStreamEvent> = {
  /** Os nomes que o app pede ao navegador para escutar. */
  readonly eventTypes: readonly Event["type"][];
  /**
   * Valida um evento vindo da rede. Devolve `null` para o que o app não entende (nome desconhecido
   * ou conteúdo fora do esperado): uma API mais nova não pode derrubar uma tela mais antiga.
   */
  parse(raw: RawStreamEvent): Event | null;
};

export type AnyStreamEvent = { type: string; seq: number; data: unknown };

/** O evento de um tipo dado, dentro da união de eventos do app. */
export type StreamEventOf<Event extends AnyStreamEvent, Type extends Event["type"]> = Extract<
  Event,
  { type: Type }
>;

export function defineStreamContract<S extends Schemas>(schemas: S): StreamContract<StreamEventFrom<S>> {
  const isKnownType = (type: string): type is keyof S & string => Object.hasOwn(schemas, type);
  return {
    eventTypes: Object.keys(schemas) as (keyof S & string)[],
    parse(raw) {
      if (!isKnownType(raw.type)) {
        return null;
      }
      const data = schemas[raw.type]!.safeParse(raw.data);
      return data.success ? ({ type: raw.type, seq: raw.seq, data: data.data } as StreamEventFrom<S>) : null;
    },
  };
}
