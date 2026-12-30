import type { ReactNode } from "react";
import { CircleHelpIcon } from "lucide-react";
import { Button } from "@foundation/ui/components/button";
import {
  Popover,
  PopoverContent,
  PopoverDescription,
  PopoverHeader,
  PopoverTitle,
  PopoverTrigger,
} from "@foundation/ui/components/popover";
import { cn } from "@foundation/ui/lib/utils";

type HelpTipProps = {
  /** O nome do botão para o leitor de tela: "O que é Previsão de orçamento?". */
  label: string;
  /** O título do balão (o nome do termo). */
  title: ReactNode;
  /** A explicação curta: duas frases, no máximo. */
  children: ReactNode;
  /** "Saiba mais": abre a explicação completa (a ajuda do app). Sem ela, o balão só explica. */
  more?: { label: string; onSelect: () => void };
  side?: "top" | "bottom" | "left" | "right";
  className?: string;
};

/**
 * O `ⓘ` ao lado de um rótulo que não se explica sozinho. Abre um balão com a explicação ao tocar,
 * clicar ou apertar Enter (não ao passar o mouse: precisa funcionar igual no celular e não pular na
 * frente de quem só está passando). Use pouco: no máximo um por bloco, nunca num botão. Se o campo
 * precisa de uma explicação longa, o rótulo é que precisa mudar.
 */
export function HelpTip({ label, title, children, more, side = "top", className }: HelpTipProps) {
  return (
    <Popover>
      <PopoverTrigger
        render={
          <Button
            type="button"
            variant="ghost"
            size="icon-xs"
            aria-label={label}
            className={cn(
              "size-5 rounded-full text-muted-foreground hover:text-foreground pointer-coarse:size-7",
              className,
            )}
          />
        }
      >
        <CircleHelpIcon className="size-3.5" />
      </PopoverTrigger>
      <PopoverContent side={side} className="w-80">
        <PopoverHeader>
          <PopoverTitle>{title}</PopoverTitle>
          <PopoverDescription render={<div />}>{children}</PopoverDescription>
        </PopoverHeader>
        {more ? (
          <Button variant="link" size="xs" className="self-start px-0" onClick={more.onSelect}>
            {more.label}
          </Button>
        ) : null}
      </PopoverContent>
    </Popover>
  );
}
