import { MoonIcon, SunIcon } from "lucide-react";
import { Button } from "@foundation/ui/components/button";
import { Tooltip, TooltipContent, TooltipTrigger } from "@foundation/ui/components/tooltip";
import { HelpButton } from "@foundation/app-shell/help/help-button";
import { NotificationBell } from "@foundation/app-shell/notifications/notification-bell";
import { PaletteButton } from "@foundation/app-shell/palette/command-palette";
import { revealAppearanceFrom, useResolvedTheme } from "@/features/preferences/appearance";
import { updatePreferences } from "@/features/preferences/preferences";
import { StreamStatus } from "@/features/stream/components/stream-status";

/**
 * O que o app põe no cabeçalho: o estado do tempo real, a busca (paleta), a ajuda, os avisos e o tema. Ação nova do cabeçalho entra aqui.
 */
export function HeaderActions() {
  const theme = useResolvedTheme();

  return (
    <>
      <StreamStatus />

      <PaletteButton />

      <HelpButton />

      <NotificationBell />

      <Tooltip>
        <TooltipTrigger
          render={
            <Button
              variant="ghost"
              size="icon-sm"
              onClick={(event) => {
                revealAppearanceFrom(event.currentTarget);
                updatePreferences({ theme: theme === "dark" ? "light" : "dark" });
              }}
              aria-label="Alternar entre tema claro e escuro"
            />
          }
        >
          {theme === "dark" ? <SunIcon /> : <MoonIcon />}
        </TooltipTrigger>
        <TooltipContent side="bottom">Alternar tema</TooltipContent>
      </Tooltip>
    </>
  );
}
