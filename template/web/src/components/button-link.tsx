import { createLink } from "@tanstack/react-router";
import type { VariantProps } from "class-variance-authority";
import type { ComponentProps } from "react";
import { buttonVariants } from "@foundation/ui/components/button";
import { cn } from "@foundation/ui/lib/utils";

function ButtonAnchor({
  variant,
  size,
  className,
  children,
  ...props
}: ComponentProps<"a"> & VariantProps<typeof buttonVariants>) {
  return (
    <a data-slot="button" className={cn(buttonVariants({ variant, size }), className)} {...props}>
      {children}
    </a>
  );
}

/**
 * Link com aparência de botão. Para NAVEGAR use este, não um `Button`: continua sendo um link de
 * verdade (leitor de tela anuncia "link", abre em nova aba, mostra o endereço), com as rotas
 * tipadas do roteador.
 */
export const ButtonLink = createLink(ButtonAnchor);
