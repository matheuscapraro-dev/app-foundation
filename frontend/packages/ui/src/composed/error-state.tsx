import { RotateCwIcon, TriangleAlertIcon } from "lucide-react";
import type { ReactNode } from "react";
import { Button } from "@foundation/ui/components/button";
import {
  Empty,
  EmptyContent,
  EmptyDescription,
  EmptyHeader,
  EmptyMedia,
  EmptyTitle,
} from "@foundation/ui/components/empty";
import { cn } from "@foundation/ui/lib/utils";

type ErrorStateProps = {
  title: string;
  description: string;
  /** Identificador do erro para a pessoa informar ao suporte. */
  supportCode?: string;
  /** Mostra o botão "Tentar de novo". */
  onRetry?: () => void;
  icon?: ReactNode;
  /** Ações extras (ex.: "Ir para o início"). */
  children?: ReactNode;
  /** `block`: dentro de uma tela, com borda. `screen`: ocupa a tela inteira. */
  layout?: "block" | "screen";
};

/**
 * Estado de erro padrão: o que houve, o que a pessoa pode fazer e, quando existe, o código que
 * liga a falha aos logs. Serve para um bloco que não carregou e para a tela inteira.
 */
export function ErrorState({
  title,
  description,
  supportCode,
  onRetry,
  icon,
  children,
  layout = "block",
}: ErrorStateProps) {
  return (
    <Empty className={cn(layout === "block" ? "border" : "min-h-dvh")} role="alert">
      <EmptyHeader>
        <EmptyMedia variant="icon">{icon ?? <TriangleAlertIcon />}</EmptyMedia>
        <EmptyTitle>{title}</EmptyTitle>
        <EmptyDescription>{description}</EmptyDescription>
      </EmptyHeader>
      {onRetry || children ? (
        <EmptyContent>
          {onRetry ? (
            <Button variant="outline" onClick={onRetry}>
              <RotateCwIcon data-icon="inline-start" />
              Tentar de novo
            </Button>
          ) : null}
          {children}
        </EmptyContent>
      ) : null}
      {supportCode ? (
        <p className="text-xs text-muted-foreground">
          Código de suporte: <span className="font-mono select-all">{supportCode}</span>
        </p>
      ) : null}
    </Empty>
  );
}
