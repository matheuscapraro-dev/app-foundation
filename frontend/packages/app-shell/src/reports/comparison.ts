// Com que período os cartões da tela se comparam: a tela de relatórios diz, e cada cartão escreve de acordo.
import { createContext, use } from "react";
import { comparedWith, type ReportComparison } from "./numbers";

export const ComparisonContext = createContext<ReportComparison | undefined>(undefined);

/** Escreve o texto de uma comparação com o nome do período com que se compara. */
export function useComparedWith(): (text: string) => string {
  const compare = use(ComparisonContext);
  return (text) => comparedWith(text, compare);
}
