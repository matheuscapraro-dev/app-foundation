import { paletteClasses } from "@foundation/ui/lib/palette";
import { cn } from "@foundation/ui/lib/utils";

/** Uma bolinha da cor, para acompanhar um nome (etapa, etiqueta). Decorativa: o nome diz o que é. */
export function ColorDot({ color, className }: { color: string; className?: string }) {
  return (
    <span
      aria-hidden="true"
      data-slot="color-dot"
      className={cn("inline-block size-2.5 shrink-0 rounded-full", paletteClasses(color).solid, className)}
    />
  );
}
