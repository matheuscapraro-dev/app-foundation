import { useStore } from "@tanstack/react-store";
import { MonitorIcon, MoonIcon, Rows3Icon, Rows4Icon, SunIcon, type LucideIcon } from "lucide-react";
import type { Density, Palette } from "@foundation/tokens";
import { cn } from "@foundation/ui/lib/utils";
import { revealAppearanceFrom } from "../appearance";
import { preferences, updatePreferences, type Theme } from "../preferences";

type Option<T extends string> = {
  value: T;
  label: string;
  description: string;
} & ({ icon: LucideIcon; swatch?: never } | { swatch: Palette; icon?: never });

const THEMES: Option<Theme>[] = [
  { value: "light", label: "Claro", description: "Fundo claro, sempre.", icon: SunIcon },
  { value: "dark", label: "Escuro", description: "Fundo escuro, sempre.", icon: MoonIcon },
  { value: "system", label: "Sistema", description: "Acompanha o seu dispositivo.", icon: MonitorIcon },
];

const PALETTES: Option<Palette>[] = [
  { value: "default", label: "Padrão", description: "As cores do produto.", swatch: "default" },
  {
    value: "foundation",
    label: "Foundation",
    description: "Verde-azulado e ardósia, com o símbolo da Foundation.",
    swatch: "foundation",
  },
];

const DENSITIES: Option<Density>[] = [
  {
    value: "comfortable",
    label: "Confortável",
    description: "Mais respiro entre os itens.",
    icon: Rows3Icon,
  },
  { value: "compact", label: "Compacta", description: "Mais linhas na mesma tela.", icon: Rows4Icon },
];

export function AppearanceSettings() {
  const { theme, palette, density } = useStore(preferences, (state) => state);

  return (
    <div className="grid gap-6">
      <Choice
        legend="Tema"
        name="theme"
        options={THEMES}
        value={theme}
        onChange={(value) => updatePreferences({ theme: value })}
      />
      <Choice
        legend="Cores"
        name="palette"
        options={PALETTES}
        value={palette}
        onChange={(value) => updatePreferences({ palette: value })}
      />
      <Choice
        legend="Densidade"
        name="density"
        options={DENSITIES}
        value={density}
        onChange={(value) => updatePreferences({ density: value })}
      />
    </div>
  );
}

function Choice<T extends string>({
  legend,
  name,
  options,
  value,
  onChange,
}: {
  legend: string;
  name: string;
  options: Option<T>[];
  value: T;
  onChange: (value: T) => void;
}) {
  return (
    <fieldset className="grid gap-2">
      <legend className="mb-2 text-sm font-medium">{legend}</legend>
      <div className="grid gap-3 @2xl/page:grid-cols-3">
        {options.map((option) => {
          const selected = value === option.value;
          return (
            <label
              key={option.value}
              className={cn(
                "flex cursor-pointer items-start gap-3 rounded-lg border p-3 transition-colors hover:bg-muted/50",
                "has-focus-visible:border-ring has-focus-visible:ring-3 has-focus-visible:ring-ring/50",
                selected && "border-primary/50 bg-primary/5",
              )}
            >
              <input
                type="radio"
                name={name}
                value={option.value}
                checked={selected}
                onChange={(event) => {
                  // A aparência nova se abre a partir da opção escolhida (o rótulo, que é o que se vê).
                  revealAppearanceFrom(event.currentTarget.closest("label"));
                  onChange(option.value);
                }}
                className="sr-only"
              />
              {option.swatch ? (
                <Swatch palette={option.swatch} />
              ) : (
                <option.icon className="mt-0.5 size-4 shrink-0 text-muted-foreground" />
              )}
              <span className="grid gap-0.5">
                <span className="text-sm font-medium">{option.label}</span>
                <span className="text-xs text-muted-foreground">{option.description}</span>
              </span>
            </label>
          );
        })}
      </div>
    </fieldset>
  );
}

/** Amostra da paleta: a cor de destaque e a da barra lateral, no modo (claro ou escuro) em uso. */
function Swatch({ palette }: { palette: Palette }) {
  return (
    <span
      data-theme={palette}
      className="mt-0.5 flex size-4 shrink-0 overflow-hidden rounded-full ring-1 ring-foreground/15"
    >
      <span className="w-1/2 bg-primary" />
      <span className="w-1/2 bg-sidebar" />
    </span>
  );
}
