import {
  BotIcon,
  ChevronRightIcon,
  PencilIcon,
  PlugIcon,
  PlusIcon,
  Trash2Icon,
  Undo2Icon,
  UploadIcon,
  ZapIcon,
} from "lucide-react";
import { memo, type ReactNode } from "react";
import { AuditActionNotes } from "@foundation/app-shell/audit/audit-action-notes";
import { AuditChanges } from "@foundation/app-shell/audit/audit-changes";
import {
  actorLabel,
  actorNote,
  entityLabel,
  factViews,
  recordLabel,
} from "@foundation/app-shell/audit/model";
import {
  initials,
  operationSummary,
  partsSummary,
  recordSummary,
  type AuditOperationGroup,
  type AuditOperationPart,
} from "@foundation/app-shell/audit/operations";
import { RestoreButton } from "@foundation/app-shell/audit/restore-button";
import type {
  AuditActor,
  AuditDictionary,
  AuditEntry,
  AuditOperation,
} from "@foundation/app-shell/audit/types";
import { Avatar, AvatarFallback } from "@foundation/ui/components/avatar";
import { Badge } from "@foundation/ui/components/badge";
import { cn } from "@foundation/ui/lib/utils";

const operationIcons: Record<AuditOperation, ReactNode> = {
  Created: <PlusIcon />,
  Updated: <PencilIcon />,
  Deleted: <Trash2Icon />,
  Action: <ZapIcon />,
  Restored: <Undo2Icon />,
};

const operationTones: Record<AuditOperation, string> = {
  Created: "bg-success text-background",
  Restored: "bg-success text-background",
  Deleted: "bg-destructive text-background",
  Updated: "bg-muted-foreground text-background",
  Action: "bg-primary text-background",
};

const actorIcons: Record<string, ReactNode> = {
  agent: <BotIcon />,
  automation: <ZapIcon />,
  system: <ZapIcon />,
  integration: <PlugIcon />,
  import: <UploadIcon />,
};

const timeFormat = new Intl.DateTimeFormat("pt-BR", { timeStyle: "short" });
const fullFormat = new Intl.DateTimeFormat("pt-BR", { dateStyle: "full", timeStyle: "medium" });

/** Quem fez, em imagem: as iniciais da pessoa ou o ícone do que não é pessoa, com a operação no canto. */
function ActorAvatar({ actor, operation }: { actor: AuditActor; operation: AuditOperation }) {
  return (
    <span aria-hidden="true" className="relative size-8">
      <Avatar>
        <AvatarFallback className="text-xs font-medium [&_svg]:size-4">
          {actorIcons[actor.kind] ?? (initials(actor.name) || "?")}
        </AvatarFallback>
      </Avatar>
      {/* O selo da operação, no canto de baixo, fora do círculo para não cobrir as iniciais. */}
      <span
        className={cn(
          "absolute right-0 bottom-0 flex size-4 translate-x-1 translate-y-1 items-center justify-center rounded-full ring-2 ring-card [&_svg]:size-2.5",
          operationTones[operation],
        )}
      >
        {operationIcons[operation]}
      </span>
    </span>
  );
}

/** A operação que dá o tom: a do registro, ou a mais forte entre as do que pertence a ele. */
function leadOperation(operation: AuditOperationGroup): AuditOperation {
  const all = [...operation.records, ...operation.parts.flatMap((part) => part.entries)];
  const order: AuditOperation[] = ["Deleted", "Restored", "Created", "Action", "Updated"];
  return (
    operation.records[0]?.operation ??
    order.find((candidate) => all.some((entry) => entry.operation === candidate)) ??
    "Updated"
  );
}

/** O que dá para fazer a partir de uma linha (restaurar o que foi excluído). Nulo: nada. */
export type AuditEntryActions = ((entry: AuditEntry) => ReactNode) | undefined;

/** A ação da linha: a que o app deu ou, sem ela, o "Restaurar" da casca quando o servidor diz que dá. */
function entryAction(entry: AuditEntry, dictionary: AuditDictionary, actions: AuditEntryActions): ReactNode {
  return (
    actions?.(entry) ?? (entry.restorable ? <RestoreButton entry={entry} dictionary={dictionary} /> : null)
  );
}

type RowProps = {
  operation: AuditOperationGroup;
  recordType: string | undefined;
  dictionary: AuditDictionary;
  actions: AuditEntryActions;
};

// A lista cresce a cada "ver mais antigas": as operações que já estavam na tela não são refeitas.
export const AuditOperationRow = memo(function OperationRow({
  operation,
  recordType,
  dictionary,
  actions,
}: RowProps) {
  const note = actorNote(operation.actor);
  const parts = operation.parts.reduce((sum, part) => sum + part.entries.length, 0);
  const moment = new Date(operation.occurredAt);
  return (
    <li className="relative grid grid-cols-[2rem_1fr] gap-3 pb-5 last:pb-0">
      {/* O traço que liga uma operação à próxima; a última não tem. */}
      <span
        aria-hidden="true"
        className="absolute top-9 bottom-1 left-4 w-px -translate-x-1/2 bg-border in-[li:last-child]:hidden"
      />
      <ActorAvatar actor={operation.actor} operation={leadOperation(operation)} />
      <div className="grid min-w-0 gap-2">
        <div className="flex min-w-0 items-baseline justify-between gap-3">
          <p className="min-w-0 text-sm wrap-anywhere">
            <span className="font-semibold">{actorLabel(operation.actor, dictionary)}</span>{" "}
            <span className="text-muted-foreground">{operationSummary(operation, dictionary)}</span>
          </p>
          <time
            dateTime={operation.occurredAt}
            title={fullFormat.format(moment)}
            className="shrink-0 text-xs text-muted-foreground tabular-nums"
          >
            {timeFormat.format(moment)}
          </time>
        </div>
        {note ? (
          <Badge variant="secondary" className="w-fit font-normal">
            {note}
          </Badge>
        ) : null}
        {operation.records.map((entry) => (
          <RecordBlock
            key={entry.id}
            entry={entry}
            // Na gaveta, o registro já está no título; só diz de quem é a linha de outro registro.
            titled={
              recordType === undefined || entry.entityType !== recordType || operation.records.length > 1
            }
            dictionary={dictionary}
            actions={actions}
          />
        ))}
        {parts === 0 ? null : operation.records.length === 0 ? (
          // Só o que pertence ao registro mudou: a frase já disse o quê, e os itens vêm direto.
          <PartGroups parts={operation.parts} dictionary={dictionary} actions={actions} />
        ) : (
          <PartsDisclosure
            title={`E também ${partsSummary(operation.parts, dictionary)}`}
            open={parts <= 3}
            parts={operation.parts}
            dictionary={dictionary}
            actions={actions}
          />
        )}
        {operation.consequences.length > 0 ? (
          <PartsDisclosure
            title={`Mudou junto: ${partsSummary(operation.consequences, dictionary)}`}
            open={false}
            parts={operation.consequences}
            dictionary={dictionary}
            actions={actions}
          />
        ) : null}
      </div>
    </li>
  );
});

type PartsProps = {
  parts: readonly AuditOperationPart[];
  dictionary: AuditDictionary;
  actions: AuditEntryActions;
};

/** Um grupo de linhas a um clique: a frase resume, e abrir mostra cada uma. */
function PartsDisclosure({ title, open, ...groups }: PartsProps & { title: string; open: boolean }) {
  return (
    <details className="group/parts min-w-0" open={open}>
      <summary className="flex w-fit cursor-pointer list-none items-center gap-1 rounded text-xs font-medium text-muted-foreground hover:text-foreground [&::-webkit-details-marker]:hidden">
        <ChevronRightIcon className="size-3.5 shrink-0 transition-transform group-open/parts:rotate-90" />
        {title}
      </summary>
      <div className="mt-2">
        <PartGroups {...groups} />
      </div>
    </details>
  );
}

/** O que pertence ao registro, por tipo; o nome do tipo só aparece quando há mais de um. */
function PartGroups({ parts, dictionary, actions }: PartsProps) {
  return (
    <div className="grid gap-3 border-l-2 pl-3">
      {parts.map((part) => (
        <div key={part.type} className="grid gap-1.5">
          {parts.length > 1 ? (
            <p className="text-xs font-medium tracking-wide text-muted-foreground uppercase">
              {entityLabel(part.type, dictionary)}
            </p>
          ) : null}
          {part.entries.map((entry) => (
            <PartLine key={entry.id} entry={entry} dictionary={dictionary} actions={actions} />
          ))}
        </div>
      ))}
    </div>
  );
}

/** O tamanho e a assinatura do arquivo ao lado do nome dele, em segundo plano. */
function EntityFacts({ entry, dictionary }: { entry: AuditEntry; dictionary: AuditDictionary }) {
  return factViews(entry, dictionary).map((fact) => (
    <span key={fact.field} title={fact.full} className="text-xs text-muted-foreground tabular-nums">
      {fact.text}
    </span>
  ));
}

function RecordBlock({
  entry,
  titled,
  dictionary,
  actions,
}: {
  entry: AuditEntry;
  titled: boolean;
  dictionary: AuditDictionary;
  actions: AuditEntryActions;
}) {
  const name = recordLabel(entry, dictionary);
  const action = entryAction(entry, dictionary, actions);
  return (
    <div className="grid min-w-0 gap-2">
      {titled ? (
        <p className="text-sm">
          <span className="text-muted-foreground">{entityLabel(entry.entityType, dictionary)}</span>
          {name ? <span className="font-medium"> · {name}</span> : null}{" "}
          <EntityFacts entry={entry} dictionary={dictionary} />
        </p>
      ) : null}
      <AuditActionNotes entry={entry} dictionary={dictionary} />
      <AuditChanges entry={entry} dictionary={dictionary} />
      {action ? <div>{action}</div> : null}
    </div>
  );
}

const partWords: Record<AuditOperation, string> = {
  Created: "entrou",
  Updated: "mudou",
  Deleted: "saiu",
  Restored: "voltou",
  Action: "",
};

function PartLine({
  entry,
  dictionary,
  actions,
}: {
  entry: AuditEntry;
  dictionary: AuditDictionary;
  actions: AuditEntryActions;
}) {
  const name = recordLabel(entry, dictionary);
  const action = entryAction(entry, dictionary, actions);
  return (
    <div className="grid min-w-0 gap-1.5">
      <p className="flex min-w-0 flex-wrap items-center gap-x-2 gap-y-1 text-sm">
        <span
          aria-hidden="true"
          className={cn(
            "flex size-4 shrink-0 items-center justify-center rounded-full [&_svg]:size-2.5",
            operationTones[entry.operation],
          )}
        >
          {operationIcons[entry.operation]}
        </span>
        <span className={cn("min-w-0 wrap-anywhere", entry.operation === "Deleted" && "line-through")}>
          {name ?? entityLabel(entry.entityType, dictionary)}
        </span>
        <span className="text-xs text-muted-foreground">
          {entry.operation === "Action" ? recordSummary(entry, dictionary) : partWords[entry.operation]}
        </span>
        <EntityFacts entry={entry} dictionary={dictionary} />
      </p>
      <AuditActionNotes entry={entry} dictionary={dictionary} />
      <AuditChanges entry={entry} dictionary={dictionary} part named={name} />
      {action ? <div>{action}</div> : null}
    </div>
  );
}
