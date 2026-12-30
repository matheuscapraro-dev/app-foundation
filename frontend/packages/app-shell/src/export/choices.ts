// As escolhas da última vez (formato, colunas, abas), por planilha, neste navegador. Das colunas guarda só
// o que a pessoa mudou: coluna nova no app aparece do jeito que o app quis.
import { z } from "zod";

const choicesSchema = z.object({
  format: z.enum(["xlsx", "csv", "pdf"]),
  /** Só o que a pessoa marcou ou desmarcou diferente do padrão. */
  columns: z.record(z.string(), z.boolean()),
  groupBy: z.string().nullable(),
});

export type SheetChoices = z.infer<typeof choicesSchema>;

const DEFAULT_CHOICES: SheetChoices = { format: "xlsx", columns: {}, groupBy: null };

const storageKey = (fileName: string) => `foundation:planilha:${fileName}`;

export function readChoices(fileName: string): SheetChoices {
  try {
    const saved = choicesSchema.safeParse(JSON.parse(localStorage.getItem(storageKey(fileName)) ?? "null"));
    return saved.success ? saved.data : DEFAULT_CHOICES;
  } catch {
    return DEFAULT_CHOICES;
  }
}

export function saveChoices(fileName: string, choices: SheetChoices) {
  try {
    localStorage.setItem(storageKey(fileName), JSON.stringify(choices));
  } catch {
    // Sem espaço ou navegação anônima: baixa igual, só não lembra.
  }
}
