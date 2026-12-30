import type { ReactNode } from "react";

/** Como um indicador é calculado, com os números de agora, para quem quer conferir a conta. */
export type MetricExplanation = {
  /** O que o indicador quer dizer, numa frase: "Das propostas que tiveram resposta, quantas viraram pedido." */
  meaning: ReactNode;
  /** A conta por extenso: "Aceitas ÷ (aceitas + perdidas)". */
  formula: string;
  /** Os termos com os números de agora: [{ label: "Aceitas", value: "12" }, …]. */
  terms?: readonly { label: string; value: string }[];
  /** A conta feita: "12 ÷ 30 = 40%". */
  result?: string;
  /** O recorte ou a ressalva: "Últimos 30 dias, pelo dia da resposta." */
  note?: ReactNode;
};

/**
 * O corpo do "como calculamos" de um indicador: o que ele quer dizer, a fórmula, os números que entraram e a
 * conta feita. Usado dentro do balão do `SummaryCard` (prop `explain`), mas serve em qualquer balão ou ajuda.
 */
export function MetricFormula({ meaning, formula, terms, result, note }: MetricExplanation) {
  return (
    <div className="grid gap-2 text-sm">
      <p>{meaning}</p>
      <p className="rounded-md bg-muted px-2 py-1.5 font-medium text-foreground">{formula}</p>
      {terms && terms.length > 0 ? (
        <dl className="grid grid-cols-[1fr_auto] gap-x-3 gap-y-0.5">
          {terms.map((term) => (
            <div key={term.label} className="contents">
              <dt className="text-muted-foreground">{term.label}</dt>
              <dd className="text-right text-foreground tabular-nums">{term.value}</dd>
            </div>
          ))}
        </dl>
      ) : null}
      {result ? <p className="font-medium text-foreground tabular-nums">= {result}</p> : null}
      {note ? <p className="text-xs text-muted-foreground">{note}</p> : null}
    </div>
  );
}
