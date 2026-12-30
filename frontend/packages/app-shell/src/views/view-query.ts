// O que uma visão salva guarda: os filtros e a ordem da lista, como texto. Cada app escolhe quais
// campos da busca entram (nunca a página nem a visão aplicada); aqui fica a ida e a volta, iguais em
// todos, para uma visão salva hoje continuar abrindo amanhã.

/** Os campos escolhidos viram o texto que a visão guarda. Vazio (`undefined`, `""`, lista vazia) fica de fora. */
export function toViewQuery(values: Record<string, unknown>): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(values)) {
    if (
      value === undefined ||
      value === null ||
      value === "" ||
      (Array.isArray(value) && value.length === 0)
    ) {
      continue;
    }
    params.set(key, JSON.stringify(value));
  }
  return params.toString();
}

/**
 * O contrário de {@link toViewQuery}. O `schema` é o da busca da tela (o do zod serve): valor que ele
 * não aceita mais some sem quebrar, como num link velho.
 */
export function fromViewQuery<T>(query: string, schema: { parse: (raw: unknown) => T }): T {
  const raw: Record<string, unknown> = {};
  for (const [key, value] of new URLSearchParams(query)) {
    try {
      raw[key] = JSON.parse(value);
    } catch {
      raw[key] = value;
    }
  }
  return schema.parse(raw);
}
