import { SelectBox, type SelectBoxOption } from "@foundation/ui/composed/select-box";
import { textValue } from "@foundation/app-shell/lib/form";
import { FormField, type FieldBaseProps } from "@foundation/app-shell/form/form-field";

type SelectFieldProps = FieldBaseProps & {
  options: readonly SelectBoxOption[];
  placeholder?: string;
  /** Mostra o botão de tirar a escolha (o campo volta a vazio). */
  clearable?: boolean;
  /** Busca no topo da lista; por padrão liga sozinha com muitas opções. */
  searchable?: boolean;
};

/** Escolha entre opções, numa lista com a cara do app (teclado e leitor de tela incluídos). */
export function SelectField({
  field,
  label,
  description,
  help,
  options,
  placeholder = "Selecionar",
  clearable,
  searchable,
}: SelectFieldProps) {
  return (
    <FormField field={field} label={label} description={description} help={help}>
      {(control) => (
        <SelectBox
          {...control}
          options={options}
          placeholder={placeholder}
          clearable={clearable}
          searchable={searchable}
          value={textValue(field) || null}
          onValueChange={(value) => field.handleChange(value ?? "")}
          onOpenChange={(open) => {
            if (!open) field.handleBlur();
          }}
        />
      )}
    </FormField>
  );
}
