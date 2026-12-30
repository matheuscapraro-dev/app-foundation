import type { ComponentProps, ReactNode } from "react";
import { Textarea } from "@foundation/ui/components/textarea";
import { textValue } from "@foundation/app-shell/lib/form";
import { FormField, type FieldBaseProps } from "@foundation/app-shell/form/form-field";

type TextareaFieldProps = FieldBaseProps &
  Omit<ComponentProps<typeof Textarea>, "value" | "onChange" | "onBlur" | "name" | "id"> & {
    /** Algo entre o rótulo e a caixa de texto (ex.: atalhos que preenchem o campo). */
    above?: ReactNode;
  };

export function TextareaField({
  field,
  label,
  description,
  help,
  above,
  ...textareaProps
}: TextareaFieldProps) {
  return (
    <FormField field={field} label={label} description={description} help={help}>
      {(control) => (
        <>
          {above}
          <Textarea
            {...control}
            value={textValue(field)}
            onBlur={field.handleBlur}
            onChange={(event) => field.handleChange(event.target.value)}
            {...textareaProps}
          />
        </>
      )}
    </FormField>
  );
}
