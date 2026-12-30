// A moldura dos campos de formulário do app. Todo campo sai de `FormField`, que liga rótulo, dica
// e erro ao controle (inclusive para leitores de tela); cada campo concreto (`TextField`,
// `MoneyField`, `SelectField`...) só escolhe o controle. Campo novo entra nesta pasta do mesmo
// jeito, ou usa `FormField` direto na tela.
//
// Uso: `<form.Field name="email">{(field) => <TextField field={field} label="E-mail" />}</form.Field>`
import type { AnyFieldApi } from "@tanstack/react-form";
import { useId, type ReactNode } from "react";
import { Field, FieldDescription, FieldError, FieldLabel } from "@foundation/ui/components/field";
import { fieldMessages, isInvalid } from "@foundation/app-shell/lib/form";

/** O que o controle precisa receber para ficar ligado ao rótulo, à dica e ao erro do campo. */
export type FieldControlProps = {
  id: string;
  name: string;
  "aria-invalid": true | undefined;
  "aria-describedby": string | undefined;
};

type FormFieldProps = {
  /** O campo do TanStack Form, vindo de `<form.Field name="...">`. */
  field: AnyFieldApi;
  label: string;
  /** Dica exibida abaixo do campo enquanto não há erro. */
  description?: string;
  /**
   * A explicação do que o campo significa, ao lado do rótulo (o `HelpTip` com o termo da ajuda do
   * app). Só nos campos cujo rótulo não se explica sozinho.
   */
  help?: ReactNode;
  /** Desenha o controle. Espalhe o que recebe no elemento que a pessoa usa (input, select, botão). */
  children: (control: FieldControlProps) => ReactNode;
};

/** A moldura de um campo: rótulo em cima, controle no meio e, embaixo, o erro ou a dica. */
export function FormField({ field, label, description, help, children }: FormFieldProps) {
  const id = useId();
  const invalid = isInvalid(field);
  const descriptionId = `${id}-description`;
  const errorId = `${id}-error`;

  return (
    <Field data-invalid={invalid || undefined}>
      {help ? (
        <div className="flex items-center gap-1">
          <FieldLabel htmlFor={id}>{label}</FieldLabel>
          {help}
        </div>
      ) : (
        <FieldLabel htmlFor={id}>{label}</FieldLabel>
      )}
      {children({
        id,
        name: field.name,
        "aria-invalid": invalid || undefined,
        "aria-describedby": invalid ? errorId : description ? descriptionId : undefined,
      })}
      {invalid ? (
        <FieldError id={errorId} errors={fieldMessages(field)} />
      ) : description ? (
        <FieldDescription id={descriptionId}>{description}</FieldDescription>
      ) : null}
    </Field>
  );
}

/** O que todo campo concreto recebe, além das opções do seu controle. */
export type FieldBaseProps = Pick<FormFieldProps, "field" | "label" | "description" | "help">;
