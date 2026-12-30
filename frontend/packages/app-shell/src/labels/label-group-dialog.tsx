import { useId, useState, type FormEvent } from "react";
import { Checkbox } from "@foundation/ui/components/checkbox";
import { Input } from "@foundation/ui/components/input";
import { Switch } from "@foundation/ui/components/switch";
import { FormAlert, SubmitButton } from "@foundation/ui/composed/form";
import {
  ResponsiveDialog,
  ResponsiveDialogClose,
  ResponsiveDialogFooter,
} from "@foundation/ui/composed/responsive-dialog";
import { SegmentedControl } from "@foundation/ui/composed/segmented-control";
import { ApiError } from "@foundation/app-shell/http/errors";
import { notifySuccess } from "@foundation/app-shell/lib/notify";
import { useSaveLabelGroup } from "@foundation/app-shell/labels/api";
import { groupName, SELECTION_LABELS } from "@foundation/app-shell/labels/model";
import type { LabelGroup, LabelScope, LabelSelection } from "@foundation/app-shell/labels/types";

type LabelGroupDialogProps = {
  open: boolean;
  /** O grupo a alterar; nulo cria um novo. */
  group: LabelGroup | null;
  /** Os escopos do app (do catálogo). */
  scopes: readonly LabelScope[];
  /** O que "obrigatória" quer dizer neste app ("O registro só fecha com uma etiqueta deste grupo."). */
  requiredHint: string;
  onClose: () => void;
};

/** Criar ou alterar um grupo de etiquetas: o nome e a regra (uma ou várias, onde vale, se é obrigatório). */
export function LabelGroupDialog({ open, group, scopes, requiredHint, onClose }: LabelGroupDialogProps) {
  return (
    <ResponsiveDialog
      open={open}
      onOpenChange={(next) => {
        if (!next) onClose();
      }}
      title={group ? `Regras de ${group.name}` : "Novo grupo de etiquetas"}
      description="Um grupo junta etiquetas com a mesma regra, como Segmento ou Prioridade."
    >
      {open ? (
        <GroupForm
          key={group?.id ?? "new"}
          group={group}
          scopes={scopes}
          requiredHint={requiredHint}
          onDone={onClose}
        />
      ) : null}
    </ResponsiveDialog>
  );
}

function GroupForm({
  group,
  scopes,
  requiredHint,
  onDone,
}: Omit<LabelGroupDialogProps, "open" | "onClose"> & { onDone: () => void }) {
  const save = useSaveLabelGroup();
  const [name, setName] = useState(group?.name ?? "");
  const [selection, setSelection] = useState<LabelSelection>(group?.selection ?? "Many");
  // Com um escopo só, o grupo vale nele: a escolha nem aparece.
  const [chosen, setChosen] = useState<string[]>(
    group?.scopes ?? scopes.map((scope) => scope.id).slice(0, 1),
  );
  const [required, setRequired] = useState(group?.required ?? false);
  const [errors, setErrors] = useState<{ name?: string; scopes?: string; form?: string }>({});
  const nameId = useId();
  const requiredId = useId();

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const parsed = groupName.safeParse(name);
    const next = {
      name: parsed.success ? undefined : parsed.error.issues[0]?.message,
      scopes: chosen.length === 0 ? "Escolha onde o grupo vale." : undefined,
    };
    if (next.name || next.scopes) {
      setErrors(next);
      return;
    }

    const body = { name: name.trim(), selection, scopes: chosen, required };
    save.mutate(group ? { ...body, id: group.id } : body, {
      onSuccess: () => {
        notifySuccess(group ? `Grupo ${body.name} salvo.` : `Grupo ${body.name} criado.`);
        onDone();
      },
      onError: (failure) =>
        setErrors(
          failure instanceof ApiError
            ? {
                name: failure.fieldErrors.name?.[0],
                scopes: failure.fieldErrors.scopes?.[0],
                form: failure.hasFieldErrors ? undefined : failure.message,
              }
            : { form: "Não foi possível salvar o grupo." },
        ),
    });
  };

  return (
    <form noValidate className="grid gap-4" onSubmit={submit}>
      <FormAlert message={errors.form} />

      <div className="grid gap-1.5">
        <label htmlFor={nameId} className="text-sm font-medium">
          Nome
        </label>
        <Input
          id={nameId}
          value={name}
          // O diálogo abre para escrever o nome.
          autoFocus
          placeholder="Segmento"
          aria-invalid={errors.name ? true : undefined}
          onChange={(event) => {
            setName(event.target.value);
            setErrors((current) => ({ ...current, name: undefined }));
          }}
        />
        {errors.name ? (
          <p role="alert" className="text-xs text-destructive">
            {errors.name}
          </p>
        ) : null}
      </div>

      <div className="grid gap-1.5">
        <span className="text-sm font-medium">Por registro</span>
        <SegmentedControl
          label="Quantas etiquetas do grupo por registro"
          value={selection}
          onValueChange={setSelection}
          options={(["Many", "One"] as const).map((value) => ({ value, label: SELECTION_LABELS[value] }))}
          stretch
        />
      </div>

      {scopes.length > 1 ? (
        <fieldset className="grid gap-1.5">
          <legend className="mb-1.5 text-sm font-medium">Vale em</legend>
          {scopes.map((scope) => (
            <label key={scope.id} className="flex items-center gap-2 text-sm">
              <Checkbox
                checked={chosen.includes(scope.id)}
                onCheckedChange={(checked) => {
                  setChosen((current) =>
                    checked ? [...current, scope.id] : current.filter((candidate) => candidate !== scope.id),
                  );
                  setErrors((current) => ({ ...current, scopes: undefined }));
                }}
              />
              {scope.name}
            </label>
          ))}
          {errors.scopes ? (
            <p role="alert" className="text-xs text-destructive">
              {errors.scopes}
            </p>
          ) : null}
        </fieldset>
      ) : null}

      <div className="flex items-start gap-3">
        <Switch id={requiredId} checked={required} onCheckedChange={setRequired} />
        <label htmlFor={requiredId} className="grid gap-0.5 text-sm">
          <span className="font-medium">Obrigatória</span>
          <span className="text-muted-foreground">{requiredHint}</span>
        </label>
      </div>

      <ResponsiveDialogFooter>
        <ResponsiveDialogClose>Cancelar</ResponsiveDialogClose>
        <SubmitButton pending={save.isPending}>{group ? "Salvar" : "Criar grupo"}</SubmitButton>
      </ResponsiveDialogFooter>
    </form>
  );
}
