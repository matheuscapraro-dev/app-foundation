import { CheckIcon, PlusIcon, XIcon } from "lucide-react";
import { useState, type FormEvent, type KeyboardEvent } from "react";
import { Button } from "@foundation/ui/components/button";
import { Input } from "@foundation/ui/components/input";
import { ColorPicker } from "@foundation/ui/composed/color-picker";
import type { PaletteColorName } from "@foundation/ui/lib/palette";
import { ApiError } from "@foundation/app-shell/http/errors";
import { notifySuccess } from "@foundation/app-shell/lib/notify";
import { useCreateLabel } from "@foundation/app-shell/labels/api";
import { labelName } from "@foundation/app-shell/labels/model";

// Os formulários pequenos da tela de etiquetas: o nome no lugar e a etiqueta nova de um grupo.

/** O nome no lugar: Enter (ou o ✓) salva, Esc (ou o ✕) cancela; o erro de formato aparece embaixo. */
export function NameEditor({
  label,
  onSave,
  onClose,
}: {
  label: string;
  onSave: (name: string) => void;
  onClose: () => void;
}) {
  const [value, setValue] = useState(label);
  const [error, setError] = useState<string>();

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const parsed = labelName.safeParse(value);
    if (!parsed.success) {
      setError(parsed.error.issues[0]?.message);
      return;
    }
    if (parsed.data !== label) {
      onSave(parsed.data);
    }
    onClose();
  };

  const onKeyDown = (event: KeyboardEvent) => {
    if (event.key === "Escape") {
      event.preventDefault();
      event.stopPropagation();
      onClose();
    }
  };

  return (
    <form noValidate onSubmit={submit} className="grid gap-1">
      <div className="flex items-center gap-1">
        <Input
          aria-label={`Nome de ${label}`}
          value={value}
          // Abre por um clique no nome: o campo já recebe o foco.
          autoFocus
          aria-invalid={error ? true : undefined}
          onChange={(event) => {
            setValue(event.target.value);
            setError(undefined);
          }}
          onKeyDown={onKeyDown}
          className="h-8"
        />
        <Button type="submit" variant="ghost" size="icon-sm" aria-label="Salvar">
          <CheckIcon />
        </Button>
        <Button type="button" variant="ghost" size="icon-sm" aria-label="Cancelar" onClick={onClose}>
          <XIcon />
        </Button>
      </div>
      {error ? (
        <p role="alert" className="text-xs text-destructive">
          {error}
        </p>
      ) : null}
    </form>
  );
}

export function AddLabelForm({ groupId, groupName }: { groupId: string | null; groupName: string }) {
  const create = useCreateLabel();
  const [name, setName] = useState("");
  const [color, setColor] = useState<PaletteColorName>("Gray");
  const [error, setError] = useState<string>();

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const parsed = labelName.safeParse(name);
    if (!parsed.success) {
      setError(parsed.error.issues[0]?.message);
      return;
    }
    create.mutate(
      { name: parsed.data, color, groupId },
      {
        onSuccess: () => {
          setName("");
          notifySuccess(`Etiqueta ${parsed.data} criada.`);
        },
        onError: (failure) =>
          setError(
            failure instanceof ApiError
              ? (failure.fieldErrors.name?.[0] ?? failure.message)
              : "Não foi possível criar a etiqueta.",
          ),
      },
    );
  };

  return (
    <form noValidate onSubmit={submit} className="grid gap-1">
      <div className="flex items-center gap-2">
        <ColorPicker label={`Cor da nova etiqueta em ${groupName}`} value={color} onValueChange={setColor} />
        <Input
          aria-label={`Nova etiqueta em ${groupName}`}
          placeholder="Nova etiqueta"
          value={name}
          aria-invalid={error ? true : undefined}
          onChange={(event) => {
            setName(event.target.value);
            setError(undefined);
          }}
          className="h-8 flex-1"
        />
        <Button type="submit" size="sm" variant="outline" disabled={create.isPending}>
          <PlusIcon data-icon="inline-start" />
          Adicionar
        </Button>
      </div>
      {error ? (
        <p role="alert" className="text-xs text-destructive">
          {error}
        </p>
      ) : null}
    </form>
  );
}
