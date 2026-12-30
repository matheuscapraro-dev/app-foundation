import type { ComponentProps } from "react";
import { Input } from "@foundation/ui/components/input";
import { textValue } from "@foundation/app-shell/lib/form";
import { FormField, type FieldBaseProps } from "@foundation/app-shell/form/form-field";

type TextFieldProps = FieldBaseProps &
  Omit<ComponentProps<typeof Input>, "value" | "onChange" | "onBlur" | "name" | "id">;

export function TextField({ field, label, description, help, ...inputProps }: TextFieldProps) {
  return (
    <FormField field={field} label={label} description={description} help={help}>
      {(control) => (
        <Input
          {...control}
          value={textValue(field)}
          onBlur={field.handleBlur}
          onChange={(event) => field.handleChange(event.target.value)}
          {...inputProps}
        />
      )}
    </FormField>
  );
}
