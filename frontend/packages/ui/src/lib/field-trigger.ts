import { cva, type VariantProps } from "class-variance-authority";

/**
 * A cara de todo gatilho que abre uma escolha (lista, busca, calendário): igual a um campo de texto,
 * com a borda, a altura e o foco dos campos, para que seletor, data e busca fiquem lado a lado sem
 * destoar. O texto de espera fica apagado por `data-placeholder`.
 */
export const fieldTriggerVariants = cva(
  "flex w-full min-w-0 items-center justify-between gap-1.5 rounded-lg border border-input bg-background pr-2.5 pl-3 text-left text-sm font-normal whitespace-nowrap shadow-xs transition-colors outline-none select-none hover:bg-accent/40 focus-visible:border-ring focus-visible:ring-3 focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-50 aria-invalid:border-destructive aria-invalid:ring-3 aria-invalid:ring-destructive/20 data-placeholder:text-muted-foreground data-popup-open:border-ring dark:bg-input/30 dark:hover:bg-input/50 dark:aria-invalid:border-destructive/50 dark:aria-invalid:ring-destructive/40 [&_svg]:pointer-events-none [&_svg]:shrink-0 [&_svg:not([class*='size-'])]:size-4",
  {
    variants: {
      size: {
        default: "h-9 pointer-coarse:h-10",
        sm: "h-8 rounded-[min(var(--radius-md),10px)] pointer-coarse:h-9",
      },
    },
    defaultVariants: { size: "default" },
  },
);

export type FieldTriggerSize = NonNullable<VariantProps<typeof fieldTriggerVariants>["size"]>;
