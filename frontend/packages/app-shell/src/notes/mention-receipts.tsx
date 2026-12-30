import { CheckCheckIcon, CheckIcon, ClockIcon, MailIcon, UserXIcon } from "lucide-react";
import { Link } from "@tanstack/react-router";
import type { MentionReceipt, MentionReceiptStatus, NotePerson } from "@foundation/app-shell/notes/types";
import { Button, buttonVariants } from "@foundation/ui/components/button";
import { ResponsivePopover } from "@foundation/ui/composed/responsive-popover";
import { cn } from "@foundation/ui/lib/utils";
import { formatDateTime } from "@foundation/app-shell/lib/dates";
import { timeAgo } from "@foundation/app-shell/notifications/model";
import {
  receiptChipLabel,
  receiptLabel,
  receiptMoment,
  receiptSummary,
  withNames,
  type ReceiptSummary,
} from "@foundation/app-shell/notes/receipts";

const TONE_ICON: Record<ReceiptSummary["tone"], typeof CheckIcon> = {
  pending: ClockIcon,
  delivered: CheckIcon,
  seen: CheckCheckIcon,
  read: CheckCheckIcon,
};

const STATUS_ICON: Record<MentionReceiptStatus, typeof CheckIcon> = {
  Pending: ClockIcon,
  Notified: CheckIcon,
  Seen: CheckCheckIcon,
  Read: CheckCheckIcon,
  NotNotified: UserXIcon,
};

/**
 * Para quem escreveu a nota: se o aviso de cada pessoa marcada chegou, se ela viu e se leu. Uma linha
 * curta ao pé da nota; tocar abre quem foi marcado, um por um, com a hora.
 */
export function MentionReceipts({
  receipts,
  mentions,
  className,
}: {
  receipts: readonly MentionReceipt[];
  mentions: readonly NotePerson[];
  className?: string;
}) {
  const people = withNames(receipts, mentions);
  const summary = receiptSummary(people);
  if (!summary) return null;
  const Icon = TONE_ICON[summary.tone];

  return (
    <div className={cn("flex", className)}>
      <ResponsivePopover
        title="Quem foi marcado"
        align="start"
        trigger={
          <Button
            variant="ghost"
            size="xs"
            className="-ml-1.5 h-6 gap-1 px-1.5 text-xs font-normal text-muted-foreground pointer-coarse:h-9"
            aria-label={`${summary.text}. Ver quem foi marcado`}
          />
        }
        triggerContent={
          <>
            <Icon className={cn("size-3.5", summary.tone === "read" && "text-primary")} aria-hidden="true" />
            {summary.text}
          </>
        }
      >
        <ul className="flex min-w-60 flex-col gap-2" aria-label="Quem foi marcado">
          {people.map((person) => {
            const StatusIcon = STATUS_ICON[person.status];
            const moment = receiptMoment(person);
            return (
              <li key={person.userId} className="flex items-start gap-2 text-sm">
                <StatusIcon
                  className={cn(
                    "mt-0.5 size-4 shrink-0 text-muted-foreground",
                    person.status === "Read" && "text-primary",
                  )}
                  aria-hidden="true"
                />
                <div className="min-w-0 flex-1">
                  <p className="truncate font-medium">{person.name}</p>
                  <p className="text-xs text-muted-foreground">
                    {receiptLabel(person.status)}
                    {moment ? (
                      <>
                        {" "}
                        <time dateTime={moment} title={formatDateTime(moment)}>
                          {timeAgo(moment)}
                        </time>
                      </>
                    ) : null}
                  </p>
                  {person.emailedAt && person.status !== "Read" ? (
                    <p className="flex items-center gap-1 text-xs text-muted-foreground">
                      <MailIcon className="size-3" aria-hidden="true" />
                      Também foi por e-mail
                    </p>
                  ) : null}
                </div>
              </li>
            );
          })}
        </ul>
        <Link
          to="/notifications"
          search={{ topic: "mention" }}
          className={buttonVariants({
            variant: "link",
            size: "sm",
            className: "mt-2 h-auto px-0 pointer-coarse:h-9",
          })}
        >
          Ver todas as suas menções
        </Link>
      </ResponsivePopover>
    </div>
  );
}

/**
 * Uma pastilha por pessoa marcada, com o estado de hoje ("Ana · leu há 2 h", "Bruno · ainda não viu"):
 * a lista de menções mostra tudo de uma vez, sem abrir nada. As palavras e os sinais são os da nota.
 */
export function MentionReceiptChips({
  receipts,
  mentions,
  className,
}: {
  receipts: readonly MentionReceipt[];
  mentions: readonly NotePerson[];
  className?: string;
}) {
  const people = withNames(receipts, mentions);
  if (people.length === 0) return null;

  return (
    <ul aria-label="Quem foi marcado" className={cn("flex flex-wrap gap-1.5", className)}>
      {people.map((person) => {
        const StatusIcon = STATUS_ICON[person.status];
        const moment = receiptMoment(person);
        const read = person.status === "Read";
        const emailed = Boolean(person.emailedAt) && !read;
        return (
          <li
            key={person.userId}
            title={moment ? `${receiptLabel(person.status)} em ${formatDateTime(moment)}` : undefined}
            className={cn(
              "inline-flex max-w-full min-w-0 items-center gap-1 rounded-full border px-2 py-0.5 text-xs pointer-coarse:py-1",
              read ? "border-primary/30 bg-primary/10 text-primary" : "bg-muted/60 text-muted-foreground",
            )}
          >
            <StatusIcon className="size-3.5 shrink-0" aria-hidden="true" />
            <span className="truncate font-medium text-foreground">{person.name}</span>
            <span className="shrink-0">
              <span aria-hidden="true">· </span>
              <span className="sr-only">: </span>
              {receiptChipLabel(person, timeAgo)}
            </span>
            {emailed ? (
              <MailIcon className="size-3 shrink-0" role="img" aria-label="Também foi por e-mail" />
            ) : null}
          </li>
        );
      })}
    </ul>
  );
}
