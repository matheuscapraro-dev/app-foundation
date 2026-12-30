import { useId, useState, type FormEvent } from "react";
import { Input } from "@foundation/ui/components/input";
import { Switch } from "@foundation/ui/components/switch";
import { FormAlert, SubmitButton } from "@foundation/ui/composed/form";
import {
  ResponsiveDialog,
  ResponsiveDialogClose,
  ResponsiveDialogFooter,
} from "@foundation/ui/composed/responsive-dialog";
import { notifySuccess } from "@foundation/app-shell/lib/notify";
import { ApiError } from "@foundation/app-shell/http/errors";
import { useCreateSavedView, type SavedView } from "@foundation/app-shell/views/api";

type SaveViewDialogProps = {
  open: boolean;
  board: string;
  /** Os filtros de agora, que a visão vai guardar. */
  query: string;
  canShare: boolean;
  onClose: () => void;
  onSaved: (view: SavedView) => void;
};

/** Dá um nome aos filtros, à forma e às colunas de agora; para a pessoa ou para a equipe. */
export function SaveViewDialog({ open, board, query, canShare, onClose, onSaved }: SaveViewDialogProps) {
  return (
    <ResponsiveDialog
      open={open}
      onOpenChange={(next) => {
        if (!next) onClose();
      }}
      title="Salvar visão"
      description="Guarda os filtros, a forma (quadro, tabela), as colunas e a ordem de agora."
    >
      {open ? (
        <SaveViewForm board={board} query={query} canShare={canShare} onDone={onClose} onSaved={onSaved} />
      ) : null}
    </ResponsiveDialog>
  );
}

function SaveViewForm({
  board,
  query,
  canShare,
  onDone,
  onSaved,
}: Omit<SaveViewDialogProps, "open" | "onClose"> & { onDone: () => void }) {
  const create = useCreateSavedView();
  const [name, setName] = useState("");
  const [shared, setShared] = useState(false);
  const [error, setError] = useState<{ name?: string; form?: string }>({});
  const nameId = useId();
  const sharedId = useId();

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const trimmed = name.trim();
    if (!trimmed) {
      setError({ name: "Dê um nome à visão." });
      return;
    }
    if (trimmed.length > 60) {
      setError({ name: "Use no máximo 60 caracteres." });
      return;
    }
    create.mutate(
      { board, name: trimmed, query, shared },
      {
        onSuccess: (view) => {
          notifySuccess(`Visão ${view.name} salva.`);
          onSaved(view);
          onDone();
        },
        onError: (failure) =>
          setError(
            failure instanceof ApiError
              ? {
                  name: failure.fieldErrors.name?.[0],
                  form: failure.hasFieldErrors ? undefined : failure.message,
                }
              : { form: "Não foi possível salvar a visão." },
          ),
      },
    );
  };

  return (
    <form noValidate className="grid gap-4" onSubmit={submit}>
      <FormAlert message={error.form} />
      <div className="grid gap-1.5">
        <label htmlFor={nameId} className="text-sm font-medium">
          Nome
        </label>
        <Input
          id={nameId}
          value={name}
          autoFocus
          placeholder="Paradas há mais de 7 dias"
          aria-invalid={error.name ? true : undefined}
          onChange={(event) => {
            setName(event.target.value);
            setError({});
          }}
        />
        {error.name ? (
          <p role="alert" className="text-xs text-destructive">
            {error.name}
          </p>
        ) : null}
      </div>
      {canShare ? (
        <div className="flex items-start gap-3">
          <Switch id={sharedId} checked={shared} onCheckedChange={setShared} />
          <label htmlFor={sharedId} className="grid gap-0.5 text-sm">
            <span className="font-medium">Para a equipe toda</span>
            <span className="text-muted-foreground">Todos veem esta visão. Sem isso, ela é só sua.</span>
          </label>
        </div>
      ) : null}
      <ResponsiveDialogFooter>
        <ResponsiveDialogClose>Cancelar</ResponsiveDialogClose>
        <SubmitButton pending={create.isPending}>Salvar visão</SubmitButton>
      </ResponsiveDialogFooter>
    </form>
  );
}
