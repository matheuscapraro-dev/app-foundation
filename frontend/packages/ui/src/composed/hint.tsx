import type { ReactElement, ReactNode } from "react";
import { Tooltip, TooltipContent, TooltipTrigger } from "@foundation/ui/components/tooltip";

type HintProps = {
  /** O que a dica diz. Sem texto, só mostra o elemento. */
  label: ReactNode;
  /** O elemento que recebe a dica (um botão, um ícone, um selo); vira o gatilho, sem embrulho a mais. */
  children: ReactElement;
  side?: "top" | "bottom" | "left" | "right";
  align?: "start" | "center" | "end";
};

/**
 * Uma dica curta ao parar o mouse (ou focar com o teclado) num elemento: o nome de um botão de
 * ícone, a data exata de um "há 3 dias", o nome inteiro de um arquivo cortado. Use no lugar do
 * atributo `title`, que abre a caixa do sistema, demora e não segue o tema. A dica completa o que
 * está na tela; nada importante pode existir só nela (no celular ela não aparece).
 */
export function Hint({ label, children, side = "top", align = "center" }: HintProps) {
  if (label === null || label === undefined || label === "") {
    return children;
  }

  return (
    <Tooltip>
      <TooltipTrigger render={children} />
      <TooltipContent side={side} align={align}>
        {label}
      </TooltipContent>
    </Tooltip>
  );
}
