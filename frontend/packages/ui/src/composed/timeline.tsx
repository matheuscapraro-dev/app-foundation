import type { ComponentProps, ReactNode } from "react";
import { cn } from "@foundation/ui/lib/utils";

/**
 * Uma linha do tempo: grupos (um por dia, por exemplo) com itens ligados por um traço vertical.
 * Não sabe o que os itens são; cada um traz o ícone, o texto e as ações.
 */
export function Timeline({ className, ...props }: ComponentProps<"div">) {
  return <div data-slot="timeline" className={cn("grid gap-6", className)} {...props} />;
}

export function TimelineGroup({ label, children }: { label: string; children: ReactNode }) {
  return (
    <section aria-label={label} className="grid gap-3">
      <h3 className="text-xs font-medium tracking-wide text-muted-foreground uppercase">{label}</h3>
      <ol className="grid">{children}</ol>
    </section>
  );
}

type TimelineItemProps = Omit<ComponentProps<"li">, "children"> & {
  /** O ícone no marcador (já com tamanho e cor). */
  icon: ReactNode;
  /** Destaca o marcador (ex.: uma nota, contra um fato automático). */
  tone?: "default" | "primary" | "success" | "destructive";
  children: ReactNode;
};

export function TimelineItem({ icon, tone = "default", className, children, ...props }: TimelineItemProps) {
  return (
    <li
      className={cn("relative grid grid-cols-[2rem_1fr] gap-3 pb-4 last:pb-0", className)}
      data-slot="timeline-item"
      {...props}
    >
      {/* O traço que liga um item ao próximo; o último não tem. */}
      <span
        aria-hidden="true"
        className="absolute top-8 bottom-0 left-4 w-px -translate-x-1/2 bg-border in-[li:last-child]:hidden"
      />
      <span
        aria-hidden="true"
        className={cn(
          "relative z-10 flex size-8 items-center justify-center rounded-full border bg-background [&_svg]:size-4",
          tone === "primary" && "border-primary/30 bg-primary/10 text-primary",
          tone === "success" && "border-success/30 bg-success/10 text-success",
          tone === "destructive" && "border-destructive/30 bg-destructive/10 text-destructive",
          tone === "default" && "text-muted-foreground",
        )}
      >
        {icon}
      </span>
      <div className="min-w-0 pt-1">{children}</div>
    </li>
  );
}
