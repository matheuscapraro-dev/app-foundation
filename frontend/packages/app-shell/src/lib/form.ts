import type { AnyFieldApi } from "@tanstack/react-form";
import { ApiError, errorMessage } from "@foundation/app-shell/http/errors";

/** Campo com erro que já vale mostrar (a pessoa passou por ele ou tentou enviar). */
export const isInvalid = (field: AnyFieldApi): boolean =>
  field.state.meta.isTouched && field.state.meta.errors.length > 0;

/** As mensagens de erro de um campo, venham do zod (objetos) ou do servidor (texto). */
export function fieldMessages(field: AnyFieldApi): { message: string }[] {
  return field.state.meta.errors.map((error: unknown) => ({
    message: typeof error === "string" ? error : ((error as { message?: string })?.message ?? String(error)),
  }));
}

/** O valor de um campo de texto; campo ainda sem valor conta como vazio. */
export const textValue = (field: AnyFieldApi): string => (field.state.value as string | undefined) ?? "";

export type FormErrors<TValues> = {
  /** Erro geral, mostrado no topo do formulário. */
  form?: string;
  /** Por campo, pelo nome do TanStack Form (pode ser de dentro de uma lista: `people[0].phones[1]`). */
  fields: Partial<Record<keyof TValues & string, string>>;
};

/** O valor que um caminho do TanStack Form (`a.b[0].c`) aponta, ou `undefined` se ele não existe. */
function valueAt(values: unknown, path: string): unknown {
  return path
    .split(/[.[\]]/)
    .filter((part) => part !== "")
    .reduce<unknown>(
      (current, part) =>
        current !== null && typeof current === "object" && part in current
          ? (current as Record<string, unknown>)[part]
          : undefined,
      values,
    );
}

/**
 * Converte um erro da API no formato que o TanStack Form usa para marcar campos e o formulário
 * (retorno de `validators.onSubmitAsync`). A API usa os mesmos nomes de campo do JSON enviado
 * (também dentro de listas: `people[0].phones[1]`); erro de um campo que o formulário não tem vira
 * erro geral, para nunca sumir.
 *
 * `aliases` cobre o campo que tem um nome no formulário e outro na API: `{ contactId: "contact" }`,
 * ou uma função, quando a regra vale para um grupo de campos.
 */
export function toFormErrors<TValues extends Record<string, unknown>>(
  error: unknown,
  values: TValues,
  aliases: Partial<Record<string, keyof TValues & string>> | ((apiField: string) => string) = {},
): FormErrors<TValues> {
  if (!(error instanceof ApiError) || !error.hasFieldErrors) {
    return { form: errorMessage(error), fields: {} };
  }

  const fields: Record<string, string> = {};
  const unmatched: string[] = [];

  for (const [name, messages] of Object.entries(error.fieldErrors)) {
    const message = messages.join(" ");
    const target = typeof aliases === "function" ? aliases(name) : (aliases[name] ?? name);
    if (target in values || valueAt(values, target) !== undefined) {
      fields[target] = message;
    } else {
      unmatched.push(message);
    }
  }

  // Os nomes de dentro de listas (`people[0].name`) também são campos do formulário.
  const named = fields as FormErrors<TValues>["fields"];
  return unmatched.length > 0 ? { form: unmatched.join(" "), fields: named } : { fields: named };
}
