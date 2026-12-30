import { useRouter } from "@tanstack/react-router";
import { CheckCircle2Icon, CircleIcon } from "lucide-react";
import { buttonVariants } from "@foundation/ui/components/button";
import { cn } from "@foundation/ui/lib/utils";
import type { SetupStep } from "@foundation/app-shell/help/api";

/** "2 de 6 prontos", numa barra que o leitor de tela anuncia. */
export function SetupProgressBar({ done, total, label }: { done: number; total: number; label: string }) {
  const percent = total === 0 ? 100 : Math.round((done / total) * 100);
  return (
    <div className="flex flex-col gap-1.5">
      <div className="flex items-baseline justify-between text-sm">
        <span className="font-medium">{label}</span>
        <span className="text-muted-foreground tabular-nums">
          {done} de {total} prontos
        </span>
      </div>
      <div
        role="progressbar"
        aria-label={label}
        aria-valuemin={0}
        aria-valuemax={total}
        aria-valuenow={done}
        aria-valuetext={`${done} de ${total} prontos`}
        className="h-1.5 overflow-hidden rounded-full bg-muted"
      >
        <div
          className="h-full rounded-full bg-primary transition-[width] duration-(--duration-normal) motion-reduce:transition-none"
          style={{ width: `${percent}%` }}
        />
      </div>
    </div>
  );
}

/**
 * Um link do passo para a tela onde ele se faz: link de verdade (abre em outra aba, o leitor de tela
 * anuncia), navegando sem recarregar. O endereço vem do servidor, com busca e âncora.
 */
export function StepLink({
  href,
  children,
  variant = "outline",
  className,
}: {
  href: string;
  children: string;
  variant?: "outline" | "link";
  className?: string;
}) {
  const router = useRouter();
  return (
    <a
      href={href}
      className={cn(buttonVariants({ variant, size: "sm" }), "shrink-0", className)}
      onClick={(event) => {
        if (event.metaKey || event.ctrlKey || event.shiftKey || event.button !== 0) {
          return;
        }
        event.preventDefault();
        void router.navigate({ href });
      }}
    >
      {children}
    </a>
  );
}

/** Os passos, cada um com o que é, se está pronto e o caminho para fazer (ou de quem é). */
export function SetupStepList({ steps }: { steps: readonly SetupStep[] }) {
  return (
    <ul className="flex flex-col divide-y">
      {steps.map((step) => (
        <li key={step.id} className="flex items-start gap-3 py-3 first:pt-0 last:pb-0">
          {step.done ? (
            <CheckCircle2Icon className="mt-0.5 size-5 shrink-0 text-success" aria-hidden />
          ) : (
            <CircleIcon className="mt-0.5 size-5 shrink-0 text-muted-foreground" aria-hidden />
          )}
          <div className="flex min-w-0 flex-1 flex-col gap-0.5">
            <span className={cn("text-sm font-medium", step.done && "text-muted-foreground")}>
              {step.title}
              <span className="sr-only">{step.done ? " (pronto)" : " (falta)"}</span>
            </span>
            <span className="text-sm text-muted-foreground">{step.description}</span>
            {!step.done && !step.canDo ? (
              <span className="text-xs text-muted-foreground">Quem administra a empresa faz este passo.</span>
            ) : null}
          </div>
          {!step.done && step.canDo ? <StepLink href={step.href}>Fazer agora</StepLink> : null}
        </li>
      ))}
    </ul>
  );
}
