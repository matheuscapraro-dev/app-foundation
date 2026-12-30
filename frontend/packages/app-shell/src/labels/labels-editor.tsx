import { useQuery } from "@tanstack/react-query";
import { PlusIcon } from "lucide-react";
import { useId, useState, type KeyboardEvent } from "react";
import { Button } from "@foundation/ui/components/button";
import { Checkbox } from "@foundation/ui/components/checkbox";
import { Input } from "@foundation/ui/components/input";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { LabelPill } from "@foundation/ui/composed/label-pill";
import { ApiError } from "@foundation/app-shell/http/errors";
import { labelCatalogOptions, useCreateLabel } from "@foundation/app-shell/labels/api";
import { labelName, sectionsFor, toggleLabel } from "@foundation/app-shell/labels/model";

type LabelsEditorProps = {
  /** As etiquetas que o registro tem agora. */
  selected: readonly string[];
  /** O escopo do registro (`task`): só aparecem os grupos que valem nele. */
  scope: string;
  /** Grupos que têm campo próprio na tela e não aparecem aqui. */
  hiddenGroups?: readonly string[];
  /** Quem edita registros cria etiquetas soltas ali mesmo. */
  canCreate: boolean;
  /** Cada marcação vale na hora: recebe o conjunto inteiro que deve ficar. */
  onChange: (labelIds: string[]) => void;
  onClose: () => void;
};

/**
 * Escolher as etiquetas de um registro: os grupos que valem no escopo (os de escolha única primeiro) e
 * as soltas, com busca. Digitar um nome que não existe oferece criar a etiqueta. Cada marcação vale na
 * hora; Esc na busca ou "Concluir" fecham.
 */
export function LabelsEditor({
  selected,
  scope,
  hiddenGroups = [],
  canCreate,
  onChange,
  onClose,
}: LabelsEditorProps) {
  const catalog = useQuery(labelCatalogOptions);
  const create = useCreateLabel();
  const [query, setQuery] = useState("");
  const [error, setError] = useState<string>();
  const searchId = useId();

  if (!catalog.data) {
    return <Skeleton className="h-32 w-full" aria-label="Carregando as etiquetas" />;
  }

  const term = query.trim().toLocaleLowerCase("pt-BR");
  const sections = sectionsFor(catalog.data, scope)
    .filter((section) => !section.group || !hiddenGroups.includes(section.group.id))
    .map((section) => ({
      ...section,
      labels: section.labels.filter((label) => label.name.toLocaleLowerCase("pt-BR").includes(term)),
    }))
    .filter((section) => section.labels.length > 0);
  const exists = catalog.data.labels.some((label) => label.name.toLocaleLowerCase("pt-BR") === term);
  const full = selected.length >= catalog.data.maxPerItem;

  const createLoose = () => {
    const parsed = labelName.safeParse(query);
    if (!parsed.success) {
      setError(parsed.error.issues[0]?.message);
      return;
    }
    create.mutate(
      { name: parsed.data, color: "Gray" },
      {
        onSuccess: (label) => {
          setQuery("");
          onChange([...selected, label.id]);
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

  const onKeyDown = (event: KeyboardEvent) => {
    if (event.key === "Escape") {
      event.preventDefault();
      event.stopPropagation();
      onClose();
    }
    if (event.key === "Enter" && canCreate && term && !exists && !full) {
      event.preventDefault();
      createLoose();
    }
  };

  return (
    <div className="grid gap-3 rounded-lg border bg-card p-3">
      <Input
        id={searchId}
        aria-label="Buscar etiqueta"
        placeholder={canCreate ? "Buscar ou criar etiqueta" : "Buscar etiqueta"}
        value={query}
        onChange={(event) => {
          setQuery(event.target.value);
          setError(undefined);
        }}
        onKeyDown={onKeyDown}
        // O editor abre por um clique em "Etiquetas": a busca já recebe o foco.
        autoFocus
        className="h-8"
      />

      <div className="grid max-h-72 gap-3 overflow-y-auto">
        {sections.map((section) => (
          <fieldset key={section.group?.id ?? "loose"} className="grid gap-1">
            <legend className="mb-1 text-xs font-medium text-muted-foreground">
              {section.group ? section.group.name : "Etiquetas soltas"}
              {section.group?.selection === "One" ? " · escolha uma" : null}
              {section.group?.required ? " · obrigatória" : null}
            </legend>
            {section.labels.map((label) => {
              const checked = selected.includes(label.id);
              const id = `${searchId}-${label.id}`;
              return (
                <div
                  key={label.id}
                  className="flex min-h-8 items-center gap-2 rounded-md px-1.5 hover:bg-muted pointer-coarse:min-h-10"
                >
                  <Checkbox
                    id={id}
                    checked={checked}
                    disabled={!checked && full && section.group?.selection !== "One"}
                    onCheckedChange={() => onChange(toggleLabel(selected, label, catalog.data))}
                  />
                  <label htmlFor={id} className="flex min-w-0 flex-1 cursor-pointer">
                    <LabelPill name={label.name} color={label.color} />
                  </label>
                </div>
              );
            })}
          </fieldset>
        ))}
        {sections.length === 0 ? (
          <p className="text-sm text-muted-foreground">
            {term ? "Nenhuma etiqueta com esse nome." : "Ainda não há etiquetas aqui."}
          </p>
        ) : null}
      </div>

      {full ? (
        <p className="text-xs text-muted-foreground">
          Cada registro tem no máximo {catalog.data.maxPerItem} etiquetas.
        </p>
      ) : null}
      {canCreate && term && !exists && !full ? (
        <Button
          variant="outline"
          size="sm"
          className="justify-start"
          onClick={createLoose}
          disabled={create.isPending}
        >
          <PlusIcon data-icon="inline-start" />
          Criar “{query.trim()}”
        </Button>
      ) : null}
      {error ? (
        <p role="alert" className="text-xs text-destructive">
          {error}
        </p>
      ) : null}

      <div className="flex justify-end">
        <Button size="sm" onClick={onClose}>
          Concluir
        </Button>
      </div>
    </div>
  );
}
