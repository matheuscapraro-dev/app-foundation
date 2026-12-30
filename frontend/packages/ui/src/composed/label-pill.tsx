import { paletteClasses } from "@foundation/ui/lib/palette";
import { cn } from "@foundation/ui/lib/utils";
import { Hint } from "@foundation/ui/composed/hint";

type PillLabel = { id: string; name: string; color: string };

/** Uma etiqueta como pílula: fundo suave e texto forte da mesma cor, legível nos dois temas. */
export function LabelPill({ name, color, className }: { name: string; color: string; className?: string }) {
  return (
    <span
      data-slot="label-pill"
      className={cn(
        "inline-flex max-w-40 items-center rounded-full px-2 py-0.5 text-[0.7rem] leading-4 font-medium",
        paletteClasses(color).soft,
        className,
      )}
    >
      <span className="truncate">{name}</span>
    </span>
  );
}

/**
 * As etiquetas de um item, em linha: até `max` à vista e "+N" com o resto no título (e para o
 * leitor de tela, a lista inteira). Quem usa decide a ordem.
 */
export function LabelPills({
  labels,
  max = 3,
  className,
}: {
  labels: readonly PillLabel[];
  max?: number;
  className?: string;
}) {
  if (labels.length === 0) {
    return null;
  }

  const shown = labels.slice(0, max);
  const rest = labels.slice(max);

  return (
    <ul aria-label="Etiquetas" className={cn("flex min-w-0 flex-wrap gap-1", className)}>
      {shown.map((label) => (
        <li key={label.id} className="min-w-0">
          <LabelPill name={label.name} color={label.color} />
        </li>
      ))}
      {rest.length > 0 ? (
        <li>
          <Hint label={rest.map((label) => label.name).join(", ")}>
            <span className="inline-flex items-center rounded-full bg-muted px-2 py-0.5 text-[0.7rem] leading-4 font-medium text-muted-foreground">
              <span aria-hidden="true">+{rest.length}</span>
              <span className="sr-only">e mais {rest.map((label) => label.name).join(", ")}</span>
            </span>
          </Hint>
        </li>
      ) : null}
    </ul>
  );
}
