import { CircleAlertIcon, CircleCheckIcon, CircleIcon } from "lucide-react";
import type { ReactNode } from "react";
import { Spinner } from "@foundation/ui/components/spinner";
import { cn } from "@foundation/ui/lib/utils";

export type StepStatus = "pending" | "running" | "done" | "error";

export type Step = {
  id: string;
  label: string;
  status: StepStatus;
  /** O que aconteceu na etapa (o motivo do erro, o que foi achado). */
  detail?: ReactNode;
};

const STATUS_TEXT: Record<StepStatus, string> = {
  pending: "a fazer",
  running: "em andamento",
  done: "pronto",
  error: "com problema",
};

/**
 * Uma sequência de etapas com o andamento de cada uma (conferindo uma conexão, importando um
 * arquivo). Leitores de tela ouvem cada mudança: a lista é uma região viva educada, e cada item diz
 * o próprio estado em texto, não só no ícone.
 */
export function StepList({
  steps,
  label,
  className,
}: {
  steps: readonly Step[];
  label: string;
  className?: string;
}) {
  return (
    <ol aria-label={label} aria-live="polite" data-slot="step-list" className={cn("grid gap-2", className)}>
      {steps.map((step) => (
        <li key={step.id} data-status={step.status} className="flex items-start gap-2.5 text-sm">
          <StepIcon status={step.status} />
          <span className="grid gap-0.5">
            <span
              className={cn(
                step.status === "pending" && "text-muted-foreground",
                step.status === "error" && "font-medium text-destructive",
              )}
            >
              {step.label}
              <span className="sr-only">: {STATUS_TEXT[step.status]}</span>
            </span>
            {step.detail ? <span className="text-xs text-muted-foreground">{step.detail}</span> : null}
          </span>
        </li>
      ))}
    </ol>
  );
}

function StepIcon({ status }: { status: StepStatus }) {
  const className = "mt-0.5 size-4 shrink-0";
  switch (status) {
    case "running":
      return <Spinner aria-hidden className={cn(className, "text-primary")} />;
    case "done":
      return <CircleCheckIcon aria-hidden className={cn(className, "text-primary")} />;
    case "error":
      return <CircleAlertIcon aria-hidden className={cn(className, "text-destructive")} />;
    default:
      return <CircleIcon aria-hidden className={cn(className, "text-muted-foreground")} />;
  }
}
