import { CheckIcon } from "lucide-react";
import { useState, type KeyboardEvent } from "react";
import { Button } from "@foundation/ui/components/button";
import { Popover, PopoverContent, PopoverTrigger } from "@foundation/ui/components/popover";
import {
  PALETTE_COLORS,
  paletteClasses,
  paletteLabel,
  type PaletteColorName,
} from "@foundation/ui/lib/palette";
import { cn } from "@foundation/ui/lib/utils";
import { ColorDot } from "@foundation/ui/composed/color-dot";
import { Hint } from "@foundation/ui/composed/hint";

type ColorPickerProps = {
  value: PaletteColorName;
  onValueChange: (color: PaletteColorName) => void;
  /** O que a cor pinta, para o leitor de tela (ex.: "Cor da etapa Entrada"). */
  label: string;
  disabled?: boolean;
};

/**
 * Escolha de uma cor da paleta: um botão com a bolinha da cor atual abre a grade das dez cores.
 * Na grade, é um grupo de rádio: as setas andam entre as cores e Enter ou espaço escolhem.
 */
export function ColorPicker({ value, onValueChange, label, disabled }: ColorPickerProps) {
  const [open, setOpen] = useState(false);

  const choose = (color: PaletteColorName) => {
    onValueChange(color);
    setOpen(false);
  };

  const onKeyDown = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    const columns = 5;
    const step = { ArrowRight: 1, ArrowLeft: -1, ArrowDown: columns, ArrowUp: -columns }[event.key];
    if (step === undefined) {
      return;
    }
    event.preventDefault();
    const next = (index + step + PALETTE_COLORS.length) % PALETTE_COLORS.length;
    const sibling = event.currentTarget.parentElement?.children[next];
    if (sibling instanceof HTMLElement) {
      sibling.focus();
    }
  };

  return (
    <Popover open={open} onOpenChange={setOpen}>
      <PopoverTrigger
        render={
          <Button
            variant="ghost"
            size="icon-sm"
            disabled={disabled}
            aria-label={`${label}: ${paletteLabel(value)}`}
          />
        }
      >
        <ColorDot color={value} className="size-4" />
      </PopoverTrigger>
      <PopoverContent className="w-auto p-2" align="start">
        <div role="radiogroup" aria-label={label} className="grid grid-cols-5 gap-1">
          {PALETTE_COLORS.map((color, index) => {
            const selected = color === value;
            return (
              <Hint label={paletteLabel(color)}>
                <button
                  key={color}
                  type="button"
                  role="radio"
                  aria-checked={selected}
                  aria-label={paletteLabel(color)}

                  tabIndex={selected ? 0 : -1}
                  onClick={() => choose(color)}
                  onKeyDown={(event) => onKeyDown(event, index)}
                  className={cn(
                    "flex size-8 items-center justify-center rounded-md outline-none focus-visible:ring-2 focus-visible:ring-ring pointer-coarse:size-10",
                    "hover:bg-muted",
                  )}
                >
                  <span
                    className={cn(
                      "flex size-5 items-center justify-center rounded-full text-background",
                      paletteClasses(color).solid,
                    )}
                  >
                    {selected ? <CheckIcon className="size-3.5" aria-hidden="true" /> : null}
                  </span>
                </button>
              </Hint>
            );
          })}
        </div>
      </PopoverContent>
    </Popover>
  );
}
