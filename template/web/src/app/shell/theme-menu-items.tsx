import { useStore } from "@tanstack/react-store";
import { MonitorIcon, MoonIcon, SunIcon } from "lucide-react";
import {
  DropdownMenuGroup,
  DropdownMenuLabel,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
} from "@foundation/ui/components/dropdown-menu";
import { revealAppearanceFrom } from "@/features/preferences/appearance";
import { preferences, updatePreferences, type Theme } from "@/features/preferences/preferences";

/** O tema, dentro do menu da conta. */
export function ThemeMenuItems() {
  const theme = useStore(preferences, (state) => state.theme);

  return (
    <DropdownMenuGroup>
      <DropdownMenuLabel>Tema</DropdownMenuLabel>
      <DropdownMenuRadioGroup
        value={theme}
        onValueChange={(value: Theme, details) => {
          revealAppearanceFrom(details.event.target instanceof Element ? details.event.target : null);
          updatePreferences({ theme: value });
        }}
      >
        <DropdownMenuRadioItem value="light">
          <SunIcon />
          Claro
        </DropdownMenuRadioItem>
        <DropdownMenuRadioItem value="dark">
          <MoonIcon />
          Escuro
        </DropdownMenuRadioItem>
        <DropdownMenuRadioItem value="system">
          <MonitorIcon />
          Sistema
        </DropdownMenuRadioItem>
      </DropdownMenuRadioGroup>
    </DropdownMenuGroup>
  );
}
