import NumberFlow, { type Format } from "@number-flow/react";
import { cn } from "@foundation/ui/lib/utils";

type AnimatedNumberProps = {
  value: number;
  /** As opções do `Intl.NumberFormat` (moeda, porcentagem, casas); sem nada, número inteiro. */
  format?: Format;
  locales?: Intl.LocalesArgument;
  className?: string;
};

// O mesmo ritmo dos tokens: a largura acomoda em 320 ms e os dígitos rolam um pouco mais devagar.
const EASE = "cubic-bezier(0.16, 1, 0.3, 1)";
const RESIZE = { duration: 320, easing: EASE };
const SPIN = { duration: 480, easing: EASE };
const FADE = { duration: 200, easing: "ease-out" };

/**
 * Um número que, quando muda, rola os dígitos que mudaram em vez de piscar para o valor novo (um
 * indicador que troca de escopo, um total que chega pelo tempo real). Aparece já no valor, sem
 * contar do zero; quem pediu menos movimento vê a troca seca. Para leitores de tela é só o número
 * formatado.
 */
export function AnimatedNumber({ value, format, locales = "pt-BR", className }: AnimatedNumberProps) {
  return (
    <NumberFlow
      value={value}
      format={format}
      locales={locales}
      transformTiming={RESIZE}
      spinTiming={SPIN}
      opacityTiming={FADE}
      className={cn("tabular-nums", className)}
    />
  );
}
