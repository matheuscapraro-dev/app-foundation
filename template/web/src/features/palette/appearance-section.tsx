import { useStore } from "@tanstack/react-store";
import { MonitorIcon, MoonIcon, Rows3Icon, Rows4Icon, SunIcon } from "lucide-react";
import { CommandGroup, CommandItem } from "@foundation/ui/components/command";
import { revealAppearanceFrom } from "@/features/preferences/appearance";
import { preferences, updatePreferences, type Theme } from "@/features/preferences/preferences";

const THEMES: { value: Theme; label: string; icon: typeof SunIcon }[] = [
  { value: "light", label: "Tema claro", icon: SunIcon },
  { value: "dark", label: "Tema escuro", icon: MoonIcon },
  { value: "system", label: "Tema do sistema", icon: MonitorIcon },
];

/** O tema e a densidade, pela paleta. */
export function AppearanceSection({ close }: { close: () => void }) {
  const density = useStore(preferences, (state) => state.density);
  const DensityIcon = density === "compact" ? Rows3Icon : Rows4Icon;

  return (
    <CommandGroup heading="Aparência">
      {THEMES.map((option) => (
        <CommandItem
          key={option.value}
          value={option.label}
          onSelect={() => {
            // O foco está na busca da paleta: o tema novo se abre a partir dela.
            revealAppearanceFrom(document.activeElement);
            close();
            updatePreferences({ theme: option.value });
          }}
        >
          <option.icon />
          {option.label}
        </CommandItem>
      ))}
      <CommandItem
        value="Densidade compacta confortável"
        onSelect={() => {
          close();
          updatePreferences({ density: density === "compact" ? "comfortable" : "compact" });
        }}
      >
        <DensityIcon />
        {density === "compact" ? "Densidade confortável" : "Densidade compacta"}
      </CommandItem>
    </CommandGroup>
  );
}
