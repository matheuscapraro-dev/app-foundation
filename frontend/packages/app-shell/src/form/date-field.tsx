import { DatePicker, type DatePickerProps } from "@foundation/ui/composed/date-picker";
import { textValue } from "@foundation/app-shell/lib/form";
import { FormField, type FieldBaseProps } from "@foundation/app-shell/form/form-field";

type DateFieldProps = FieldBaseProps &
  Omit<DatePickerProps, "value" | "onChange" | "id" | "name" | "aria-invalid" | "aria-describedby">;

/** Um dia ("2026-10-15", vazio quando não há), escolhido no calendário. */
export function DateField({ field, label, description, help, ...pickerProps }: DateFieldProps) {
  return (
    <FormField field={field} label={label} description={description} help={help}>
      {(control) => (
        <DatePicker
          {...control}
          {...pickerProps}
          value={textValue(field)}
          onChange={(value) => field.handleChange(value ?? "")}
          onOpenChange={(open) => {
            if (!open) field.handleBlur();
          }}
        />
      )}
    </FormField>
  );
}
