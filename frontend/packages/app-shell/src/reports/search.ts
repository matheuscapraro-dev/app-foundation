// O que todo relatório guarda na URL: a aba fica com o app; o período, a comparação, a ordem e a visão são iguais
// em todos. À parte do resto porque o roteador (que vai no pacote de entrada) só precisa disto.
import { z } from "zod";

export const PERIOD_PRESETS = [
  "7d",
  "30d",
  "90d",
  "month",
  "lastMonth",
  "quarter",
  "lastQuarter",
  "year",
  "lastYear",
  "12m",
  "custom",
] as const;
export type PeriodPreset = (typeof PERIOD_PRESETS)[number];

const isoDate = z
  .string()
  .regex(/^\d{4}-\d{2}-\d{2}$/)
  .optional()
  .catch(undefined);

/** Os campos comuns, para o app espalhar no esquema dele: `z.object({ tab: ..., ...reportSearchFields })`. */
export const reportSearchFields = {
  /** Sem período, os últimos 30 dias. `custom` usa `from` e `to`. */
  period: z.enum(PERIOD_PRESETS).optional().catch(undefined),
  from: isoDate,
  to: isoDate,
  /** Com que período comparar; sem nada, o mesmo número de dias antes. */
  compare: z.enum(["lastYear"]).optional().catch(undefined),
  /** A ordem da tabela da aba pela coluna clicada (`value`, `-value`); sem ela, a do relatório. */
  sort: z.string().max(30).optional().catch(undefined),
  /** A visão aplicada, salva ou pronta. */
  saved: z.string().max(64).optional().catch(undefined),
};

/** O período como fica na URL. */
export type PeriodSearch = { period?: PeriodPreset; from?: string; to?: string };
export type ReportSearch = PeriodSearch & { compare?: "lastYear"; sort?: string; saved?: string };

/** Um responsável na URL: o id, "me" (quem está vendo) ou "none" (sem responsável). */
const owner = z.union([z.uuid(), z.enum(["me", "none"])]);
export const ownerField = z.array(owner).max(50).optional().catch(undefined);

/** Os responsáveis da URL como a API pede: "me" vira o id de quem está vendo e "none", o sinal de sem responsável. */
export function ownersOf(owners: readonly string[] | undefined, meId: string) {
  const ids = [...new Set((owners ?? []).flatMap((id) => (id === "none" ? [] : id === "me" ? meId : id)))];
  return {
    ...(ids.length ? { ownerId: ids } : {}),
    ...(owners?.includes("none") ? { withoutOwner: true as const } : {}),
  };
}
