import { CheckIcon, CopyIcon } from "lucide-react";
import { useEffect, useState, type ComponentProps } from "react";
import { Button } from "@foundation/ui/components/button";
import { cn } from "@foundation/ui/lib/utils";

type CopyButtonProps = {
  /** O nome do valor ("CNPJ"); vira "Copiar CNPJ" e, depois de copiar, "CNPJ copiado". */
  label: string;
  value: string;
  /** Quanto tempo o botão mostra "copiado" antes de voltar. */
  feedbackMs?: number;
  /** "link": o texto "Copiar", pequeno, para ficar embaixo de um dado (como "Ligar" ou "Abrir o site"). */
  appearance?: "icon" | "link";
} & Pick<ComponentProps<typeof Button>, "size" | "className">;

/** Um botão que copia um valor e confirma por alguns segundos. */
export function CopyButton({
  label,
  value,
  feedbackMs = 2000,
  appearance = "icon",
  size = "sm",
  className,
}: CopyButtonProps) {
  const [copied, setCopied] = useState(false);

  useEffect(() => {
    if (!copied) return;
    const timer = setTimeout(() => setCopied(false), feedbackMs);
    return () => clearTimeout(timer);
  }, [copied, feedbackMs]);

  const copy = () => {
    void navigator.clipboard?.writeText(value).then(() => setCopied(true));
  };

  if (appearance === "link") {
    return (
      <button
        type="button"
        onClick={copy}
        aria-label={copied ? `${label} copiado` : `Copiar ${label}`}
        className={cn(
          "inline-flex items-center gap-1 rounded-sm text-xs font-medium text-primary outline-none hover:underline focus-visible:ring-3 focus-visible:ring-ring/50 pointer-coarse:py-1 [&_svg]:size-3",
          className,
        )}
      >
        {copied ? <CheckIcon aria-hidden="true" /> : <CopyIcon aria-hidden="true" />}
        {copied ? "Copiado" : "Copiar"}
      </button>
    );
  }

  return (
    <Button
      type="button"
      size={size}
      variant="ghost"
      className={className}
      aria-label={copied ? `${label} copiado` : `Copiar ${label}`}
      onClick={copy}
    >
      {copied ? <CheckIcon /> : <CopyIcon />}
    </Button>
  );
}
