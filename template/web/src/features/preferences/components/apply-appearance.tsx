import { useStore } from "@tanstack/react-store";
import { useEffect, useLayoutEffect } from "react";
import { applyAppearance, useResolvedTheme } from "../appearance";
import { preferences, PREFERENCES_KEY, readPreferences } from "../preferences";

/** Mantém o <html> em dia com as preferências. Montado uma vez, na raiz do app; não desenha nada. */
export function ApplyAppearance() {
  const theme = useResolvedTheme();
  const density = useStore(preferences, (state) => state.density);
  const palette = useStore(preferences, (state) => state.palette);

  useLayoutEffect(() => {
    applyAppearance(theme, density, palette);
  }, [theme, density, palette]);

  // Outra aba mudou a preferência: esta acompanha.
  useEffect(() => {
    const onStorage = (event: StorageEvent) => {
      if (event.key === PREFERENCES_KEY) {
        preferences.setState(() => readPreferences());
      }
    };
    window.addEventListener("storage", onStorage);
    return () => window.removeEventListener("storage", onStorage);
  }, []);

  return null;
}
