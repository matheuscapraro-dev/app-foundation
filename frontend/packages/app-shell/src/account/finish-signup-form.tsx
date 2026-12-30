import { useForm } from "@tanstack/react-form";
import { FieldGroup } from "@foundation/ui/components/field";
import { FormAlert, SubmitButton } from "@foundation/ui/composed/form";
import { TextField } from "@foundation/app-shell/form/text-field";
import { toFormErrors } from "@foundation/app-shell/lib/form";
import { useCompleteSignup } from "@foundation/app-shell/identity/queries";
import { finishSignupSchema } from "@foundation/app-shell/identity/model";

/** O último passo de quem entrou pelo provedor de identidade pela primeira vez: o nome da empresa. */
export function FinishSignupForm() {
  const complete = useCompleteSignup();

  const form = useForm({
    defaultValues: { companyName: "" },
    validators: {
      onChange: finishSignupSchema,
      onSubmitAsync: async ({ value }) => {
        try {
          await complete.mutateAsync(value);
          return null;
        } catch (error) {
          return toFormErrors(error, value);
        }
      },
    },
  });

  return (
    <form
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        void form.handleSubmit();
      }}
    >
      <FieldGroup>
        <form.Subscribe selector={(state) => state.errorMap.onSubmit}>
          {(error) => <FormAlert message={typeof error === "string" ? error : undefined} />}
        </form.Subscribe>
        <form.Field name="companyName">
          {(field) => (
            <TextField field={field} label="Nome da empresa" autoComplete="organization" autoFocus />
          )}
        </form.Field>
        <form.Subscribe selector={(state) => state.isSubmitting}>
          {(isSubmitting) => (
            <SubmitButton pending={isSubmitting} size="lg" className="w-full">
              Criar empresa
            </SubmitButton>
          )}
        </form.Subscribe>
      </FieldGroup>
    </form>
  );
}
