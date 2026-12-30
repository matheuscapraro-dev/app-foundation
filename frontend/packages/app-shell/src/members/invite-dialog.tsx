import { useForm } from "@tanstack/react-form";
import type { Role } from "@foundation/app-shell/identity/types";
import { FieldGroup } from "@foundation/ui/components/field";
import { FormAlert, SubmitButton } from "@foundation/ui/composed/form";
import {
  ResponsiveDialog,
  ResponsiveDialogClose,
  ResponsiveDialogFooter,
} from "@foundation/ui/composed/responsive-dialog";
import { SelectField } from "@foundation/app-shell/form/select-field";
import { TextField } from "@foundation/app-shell/form/text-field";
import { toFormErrors } from "@foundation/app-shell/lib/form";
import { notifySuccess } from "@foundation/app-shell/lib/notify";
import { useInviteMember } from "@foundation/app-shell/identity/queries";
import {
  inviteSchema,
  ROLE_DESCRIPTIONS,
  roleOptions,
  type InviteValues,
} from "@foundation/app-shell/identity/model";

export function InviteDialog({
  open,
  onOpenChange,
  roles,
  roleDescriptions = ROLE_DESCRIPTIONS,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Os papéis que quem convida pode dar. */
  roles: Role[];
  /** O que cada papel faz no app, mostrado ao escolher. */
  roleDescriptions?: Record<Role, string>;
}) {
  return (
    <ResponsiveDialog
      open={open}
      onOpenChange={onOpenChange}
      title="Convidar pessoa"
      description="Ela recebe um link por e-mail, válido por 7 dias, e entra pelo provedor de identidade (cria a conta lá, se ainda não tiver)."
    >
      {open ? (
        <InviteForm roles={roles} roleDescriptions={roleDescriptions} onDone={() => onOpenChange(false)} />
      ) : null}
    </ResponsiveDialog>
  );
}

function InviteForm({
  roles,
  roleDescriptions,
  onDone,
}: {
  roles: Role[];
  roleDescriptions: Record<Role, string>;
  onDone: () => void;
}) {
  const invite = useInviteMember();
  const defaults: InviteValues = { email: "", role: roles.includes("Agent") ? "Agent" : roles[0]! };

  const form = useForm({
    defaultValues: defaults,
    validators: {
      onChange: inviteSchema,
      onSubmitAsync: async ({ value }) => {
        try {
          await invite.mutateAsync(value);
          notifySuccess(`Convite enviado para ${value.email}.`);
          return null;
        } catch (error) {
          return toFormErrors(error, value);
        }
      },
    },
    onSubmit: onDone,
  });

  return (
    <form
      noValidate
      className="grid gap-4"
      onSubmit={(event) => {
        event.preventDefault();
        void form.handleSubmit();
      }}
    >
      <FieldGroup>
        <form.Subscribe selector={(state) => state.errorMap.onSubmit}>
          {(error) => <FormAlert message={typeof error === "string" ? error : undefined} />}
        </form.Subscribe>
        <form.Field name="email">
          {(field) => (
            <TextField
              field={field}
              label="E-mail"
              type="email"
              inputMode="email"
              autoComplete="off"
              autoFocus
            />
          )}
        </form.Field>
        <form.Field name="role">
          {(field) => (
            <SelectField
              field={field}
              label="Papel"
              options={roleOptions(roles)}
              description={roleDescriptions[field.state.value as Role]}
            />
          )}
        </form.Field>
      </FieldGroup>
      <ResponsiveDialogFooter>
        <ResponsiveDialogClose>Cancelar</ResponsiveDialogClose>
        <form.Subscribe selector={(state) => state.isSubmitting}>
          {(isSubmitting) => <SubmitButton pending={isSubmitting}>Enviar convite</SubmitButton>}
        </form.Subscribe>
      </ResponsiveDialogFooter>
    </form>
  );
}
