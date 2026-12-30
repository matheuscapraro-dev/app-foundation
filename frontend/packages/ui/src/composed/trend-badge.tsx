import { ArrowDownRightIcon, ArrowUpRightIcon, MinusIcon } from "lucide-react";
import { cn } from "@foundation/ui/lib/utils";

type TrendBadgeProps = {
  /** Para onde o número foi em relação ao período anterior. */
  direction: "up" | "down" | "flat";
  /** Se isso é bom, ruim ou nem um nem outro (o ciclo de venda subir é ruim). */
  tone: "positive" | "negative" | "neutral";
  /** A comparação por extenso ("+18% que nos 30 dias anteriores"). */
  children: string;
  className?: string;
};

/**
 * A comparação de um indicador com o período anterior: seta, cor de estado e o texto escrito. A cor
 * nunca vem sozinha; a seta e as palavras dizem o mesmo para quem não distingue as cores.
 */
export function TrendBadge({ direction, tone, children, className }: TrendBadgeProps) {
  const Icon = direction === "up" ? ArrowUpRightIcon : direction === "down" ? ArrowDownRightIcon : MinusIcon;

  return (
    <span
      className={cn(
        "inline-flex items-center gap-1 text-sm",
        tone === "positive" && "text-success",
        tone === "negative" && "text-destructive",
        tone === "neutral" && "text-muted-foreground",
        className,
      )}
    >
      <Icon className="size-4 shrink-0" aria-hidden="true" />
      <span className="text-muted-foreground">{children}</span>
    </span>
  );
}
