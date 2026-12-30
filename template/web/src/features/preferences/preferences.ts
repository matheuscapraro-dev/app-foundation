// Preferências deste aparelho (tema, paleta e densidade). Ficam no localStorage, validadas com zod: um
// valor antigo ou adulterado cai no padrão em vez de quebrar a tela. O script public/theme-init.js
// lê a mesma chave antes de o app subir.
import { Store } from "@tanstack/react-store";
import { palettes } from "@foundation/tokens";
import { z } from "zod";

export const PREFERENCES_KEY = "templateapp.prefs";

/**
 * Versão do que fica gravado. Na 2 a Foundation virou a paleta padrão; na 3 o claro virou o tema padrão (antes era
 * seguir o sistema). Tudo é gravado junto a cada escolha, então um valor de versão antiga igual ao padrão de então não
 * quer dizer que a pessoa o escolheu: a paleta gravada antes da 2 e o tema "system" gravado antes da 3 são descartados e
 * vale o padrão novo. Um "dark" ou "light" gravado foi escolha e fica.
 */
export const PREFERENCES_VERSION = 3;

const schema = z.object({
  theme: z.enum(["light", "dark", "system"]).catch("light"),
  /** A identidade visual (cores e símbolo); vale no claro e no escuro. */
  palette: z.enum(palettes).catch("foundation"),
  density: z.enum(["comfortable", "compact"]).catch("comfortable"),
});

export type Preferences = z.infer<typeof schema>;
export type Theme = Preferences["theme"];

export function readPreferences(): Preferences {
  try {
    const stored: unknown = JSON.parse(localStorage.getItem(PREFERENCES_KEY) ?? "{}");
    if (stored && typeof stored === "object" && (stored as { v?: unknown }).v !== PREFERENCES_VERSION) {
      return schema.parse(fromOlderVersion(stored as Record<string, unknown>));
    }
    return schema.parse(stored);
  } catch {
    return schema.parse({});
  }
}

/** O que ainda vale de um registro de versão antiga (ver PREFERENCES_VERSION). */
function fromOlderVersion(stored: Record<string, unknown>): Record<string, unknown> {
  const { palette, theme, ...rest } = stored;
  return {
    ...rest,
    ...(stored.v === 2 ? { palette } : {}),
    ...(theme === "system" ? {} : { theme }),
  };
}

export const preferences = new Store<Preferences>(readPreferences());

export function updatePreferences(patch: Partial<Preferences>): void {
  preferences.setState((current) => ({ ...current, ...patch }));
  try {
    localStorage.setItem(PREFERENCES_KEY, JSON.stringify({ v: PREFERENCES_VERSION, ...preferences.state }));
  } catch {
    // Sem localStorage (modo privado restrito): a escolha vale só até recarregar.
  }
}
