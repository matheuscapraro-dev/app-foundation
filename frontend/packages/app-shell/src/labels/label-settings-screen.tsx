import { useQuery } from "@tanstack/react-query";
import { PlusIcon, Settings2Icon, Trash2Icon } from "lucide-react";
import { useState } from "react";
import { Button } from "@foundation/ui/components/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@foundation/ui/components/card";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { ColorPicker } from "@foundation/ui/composed/color-picker";
import { InlineEdit } from "@foundation/ui/composed/inline-edit";
import { LabelPill } from "@foundation/ui/composed/label-pill";
import { Page, PageHeader } from "@foundation/ui/composed/page";
import type { PaletteColorName } from "@foundation/ui/lib/palette";
import { lazyOverlay } from "@foundation/app-shell/components/lazy-overlay";
import { QueryError } from "@foundation/app-shell/components/query-error";
import {
  labelCatalogOptions,
  useRemoveLabel,
  useRemoveLabelGroup,
  useUpdateLabel,
} from "@foundation/app-shell/labels/api";
import { AddLabelForm, NameEditor } from "@foundation/app-shell/labels/label-forms";
import { describeGroup } from "@foundation/app-shell/labels/model";
import type { LabelGroup, LabelItem } from "@foundation/app-shell/labels/types";

// O formulário do grupo e as confirmações só são baixados quando alguém abre.
const GroupDialog = lazyOverlay(() =>
  import("@foundation/app-shell/labels/label-group-dialog").then((module) => module.LabelGroupDialog),
);
const ConfirmRemoval = lazyOverlay(() =>
  import("@foundation/ui/composed/confirm-dialog").then((module) => module.ConfirmDialog),
);

type Removal = { kind: "label"; label: LabelItem } | { kind: "group"; group: LabelGroup };

type LabelSettingsScreenProps = {
  /** Como o app chama o que se etiqueta, no singular e no plural: ["tarefa", "tarefas"]. */
  itemNames?: readonly [string, string];
  /** O que "obrigatória" quer dizer neste app, no formulário do grupo. */
  requiredHint?: string;
};

/**
 * As etiquetas da empresa: os grupos (com a regra de cada um) e as soltas. Nome e cor se mudam no lugar;
 * tirar pergunta antes, porque a etiqueta sai de todos os registros.
 */
export function LabelSettingsScreen({
  itemNames = ["registro", "registros"],
  requiredHint = "O app pede uma etiqueta deste grupo antes de seguir.",
}: LabelSettingsScreenProps) {
  const catalog = useQuery(labelCatalogOptions);
  const [editingGroup, setEditingGroup] = useState<LabelGroup | "new" | null>(null);
  const [removal, setRemoval] = useState<Removal | null>(null);

  return (
    <Page className="max-w-3xl">
      <PageHeader
        title="Etiquetas"
        description="Etiquetas marcam com cor e viram filtro. Num grupo, elas ganham regra: onde valem, se é uma só por registro (um tipo) e se é obrigatória."
        actions={
          <Button
            onClick={() => setEditingGroup("new")}
            onPointerEnter={GroupDialog.preload}
            onFocus={GroupDialog.preload}
          >
            <PlusIcon data-icon="inline-start" />
            Novo grupo
          </Button>
        }
      />

      {catalog.isError ? (
        <QueryError
          error={catalog.error}
          onRetry={() => void catalog.refetch()}
          title="Não foi possível carregar as etiquetas"
        />
      ) : !catalog.data ? (
        <div className="grid gap-4" aria-busy="true" aria-label="Carregando as etiquetas">
          <Skeleton className="h-40 w-full" />
          <Skeleton className="h-40 w-full" />
        </div>
      ) : (
        <div className="grid gap-4">
          {catalog.data.groups.map((group) => (
            <Card key={group.id}>
              <CardHeader className="flex flex-wrap items-start justify-between gap-3">
                <div className="grid min-w-0 flex-1 gap-1">
                  <CardTitle>{group.name}</CardTitle>
                  <CardDescription>{describeGroup(group, catalog.data)}</CardDescription>
                </div>
                <div className="flex gap-1">
                  <Button
                    variant="ghost"
                    size="icon-sm"
                    aria-label={`Regras de ${group.name}`}
                    onClick={() => setEditingGroup(group)}
                    onPointerEnter={GroupDialog.preload}
                  >
                    <Settings2Icon />
                  </Button>
                  <Button
                    variant="ghost"
                    size="icon-sm"
                    className="text-muted-foreground hover:text-destructive"
                    aria-label={`Tirar o grupo ${group.name}`}
                    onClick={() => setRemoval({ kind: "group", group })}
                    onPointerEnter={ConfirmRemoval.preload}
                  >
                    <Trash2Icon />
                  </Button>
                </div>
              </CardHeader>
              <CardContent className="grid gap-3">
                <LabelList
                  name={group.name}
                  labels={catalog.data.labels.filter((label) => label.groupId === group.id)}
                  itemNames={itemNames}
                  onRemove={(label) => setRemoval({ kind: "label", label })}
                />
                <AddLabelForm groupId={group.id} groupName={group.name} />
              </CardContent>
            </Card>
          ))}

          <Card>
            <CardHeader>
              <CardTitle>Etiquetas soltas</CardTitle>
              <CardDescription>
                Sem regra, valem em qualquer lugar. Quem edita cria na hora de etiquetar.
              </CardDescription>
            </CardHeader>
            <CardContent className="grid gap-3">
              <LabelList
                name="Etiquetas soltas"
                labels={catalog.data.labels.filter((label) => label.groupId === null)}
                itemNames={itemNames}
                onRemove={(label) => setRemoval({ kind: "label", label })}
              />
              <AddLabelForm groupId={null} groupName="as soltas" />
            </CardContent>
          </Card>
        </div>
      )}

      <GroupDialog
        open={editingGroup !== null}
        group={editingGroup === "new" ? null : editingGroup}
        scopes={catalog.data?.scopes ?? []}
        requiredHint={requiredHint}
        onClose={() => setEditingGroup(null)}
      />
      <RemovalDialog removal={removal} itemNames={itemNames} onClose={() => setRemoval(null)} />
    </Page>
  );
}

function LabelList({
  name,
  labels,
  itemNames,
  onRemove,
}: {
  name: string;
  labels: LabelItem[];
  itemNames: readonly [string, string];
  onRemove: (label: LabelItem) => void;
}) {
  if (labels.length === 0) {
    return <p className="text-sm text-muted-foreground">Nenhuma etiqueta ainda.</p>;
  }

  return (
    <ul className="grid divide-y rounded-lg border bg-card" aria-label={`Etiquetas de ${name}`}>
      {labels.map((label) => (
        <LabelRow key={label.id} label={label} itemNames={itemNames} onRemove={() => onRemove(label)} />
      ))}
    </ul>
  );
}

function LabelRow({
  label,
  itemNames,
  onRemove,
}: {
  label: LabelItem;
  itemNames: readonly [string, string];
  onRemove: () => void;
}) {
  const update = useUpdateLabel();
  const save = (patch: Partial<{ name: string; color: PaletteColorName }>) =>
    update.mutate({ id: label.id, name: label.name, color: label.color, ...patch });

  return (
    <li className="flex items-center gap-2 px-3 py-1.5">
      <ColorPicker
        label={`Cor de ${label.name}`}
        value={label.color}
        onValueChange={(color) => save({ color })}
      />
      <InlineEdit
        label={`Nome de ${label.name}`}
        display={<LabelPill name={label.name} color={label.color} />}
        className="min-w-0 flex-1"
      >
        {(close) => <NameEditor label={label.name} onSave={(name) => save({ name })} onClose={close} />}
      </InlineEdit>
      <span className="shrink-0 text-xs text-muted-foreground tabular-nums">
        {label.usageCount} {label.usageCount === 1 ? itemNames[0] : itemNames[1]}
      </span>
      <Button
        variant="ghost"
        size="icon-sm"
        className="text-muted-foreground hover:text-destructive"
        aria-label={`Tirar ${label.name}`}
        onClick={onRemove}
        onPointerEnter={ConfirmRemoval.preload}
      >
        <Trash2Icon />
      </Button>
    </li>
  );
}

function RemovalDialog({
  removal,
  itemNames,
  onClose,
}: {
  removal: Removal | null;
  itemNames: readonly [string, string];
  onClose: () => void;
}) {
  const removeLabel = useRemoveLabel();
  const removeGroup = useRemoveLabelGroup();
  // Guarda o último pedido para o texto não sumir enquanto o diálogo fecha.
  const [last, setLast] = useState<Removal | null>(removal);
  if (removal && removal !== last) {
    setLast(removal);
  }
  const shown = removal ?? last;

  const title =
    shown?.kind === "group"
      ? `Tirar o grupo ${shown.group.name}?`
      : `Tirar a etiqueta ${shown?.label.name ?? ""}?`;
  const description =
    shown?.kind === "group"
      ? `As etiquetas do grupo saem de todos os ${itemNames[1]}.`
      : `Ela sai de todos os ${itemNames[1]}.`;

  return (
    <ConfirmRemoval
      open={removal !== null}
      onOpenChange={(open) => {
        if (!open) onClose();
      }}
      title={title}
      description={description}
      confirmLabel={shown?.kind === "group" ? "Tirar grupo" : "Tirar etiqueta"}
      destructive
      pending={removeLabel.isPending || removeGroup.isPending}
      onConfirm={() => {
        if (!shown) return;
        if (shown.kind === "group") {
          removeGroup.mutate(shown.group.id, { onSuccess: onClose });
        } else {
          removeLabel.mutate(shown.label.id, { onSuccess: onClose });
        }
      }}
    />
  );
}
