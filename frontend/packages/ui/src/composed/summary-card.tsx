import { useDeferredValue, ViewTransition, type ReactNode } from "react";
import {
  Card,
  CardAction,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from "@foundation/ui/components/card";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { HelpTip } from "@foundation/ui/composed/help-tip";
import { Hint } from "@foundation/ui/composed/hint";
import { MetricFormula, type MetricExplanation } from "@foundation/ui/composed/metric-formula";

type SummaryCardProps = {
  /** Ícone ao lado do rótulo. */
  icon: ReactNode;
  /** O que o número mede (ex.: "Contatos", "Negócios em aberto"). */
  label: string;
  /** O número em destaque, já formatado. */
  value: ReactNode;
  /** `pending` mostra um esqueleto; `error` mostra um traço no lugar do número. */
  state?: "ready" | "pending" | "error";
  /** Atalho no canto (ex.: um link "Ver todos"). */
  action?: ReactNode;
  /** Detalhes e ações abaixo do número. */
  children?: ReactNode;
  /** Como o número é calculado: põe um ⓘ ao lado do rótulo que abre a fórmula com os números de agora. */
  explain?: MetricExplanation;
};

/**
 * Cartão de indicador para painéis: um rótulo, um número grande e, se couber, um atalho e um
 * rodapé. Cuida sozinho dos estados de carregando e de erro, para todo indicador se comportar
 * igual enquanto o dado não chega.
 */
export function SummaryCard({
  icon,
  label,
  value,
  state = "ready",
  action,
  children,
  explain,
}: SummaryCardProps) {
  // O esqueleto vira o número num cruzamento, não num pulo: a troca de estado passa por uma
  // transição do React e cada estado é um <ViewTransition> à parte (chave), que sai e entra.
  const shown = useDeferredValue(state);
  return (
    <Card>
      <CardHeader>
        <CardDescription className="flex items-center gap-2 [&_svg]:size-4 [&_svg]:shrink-0">
          {icon}
          {label}
          {explain ? (
            <HelpTip label={`Como calculamos ${label}`} title={label} className="-my-1">
              <MetricFormula {...explain} />
            </HelpTip>
          ) : null}
        </CardDescription>
        <CardTitle className="text-3xl tabular-nums" aria-busy={state === "pending"}>
          <ViewTransition key={shown}>
            {shown === "pending" ? (
              <Skeleton className="h-9 w-24" />
            ) : shown === "error" ? (
              <Hint label="Não foi possível carregar">
                <span className="text-muted-foreground" role="img" aria-label="Não foi possível carregar">
                  —
                </span>
              </Hint>
            ) : (
              <span className="block">{value}</span>
            )}
          </ViewTransition>
        </CardTitle>
        {action ? <CardAction>{action}</CardAction> : null}
      </CardHeader>
      {children ? <CardContent className="grid justify-items-start gap-3">{children}</CardContent> : null}
    </Card>
  );
}
