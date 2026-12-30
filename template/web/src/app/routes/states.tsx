// O que o roteador mostra quando uma tela ainda carrega, falhou ou não existe.
import { useRouter, type ErrorComponentProps } from "@tanstack/react-router";
import { CompassIcon } from "lucide-react";
import { ApiError, errorMessage } from "@templateapp/api-client";
import { Spinner } from "@foundation/ui/components/spinner";
import { ErrorState } from "@foundation/ui/composed/error-state";
import { ButtonLink } from "@/components/button-link";

export function ScreenLoading() {
  return (
    <div className="flex min-h-dvh flex-1 items-center justify-center" aria-busy="true">
      <Spinner className="size-6 text-muted-foreground" />
    </div>
  );
}

export function ScreenError({ error, reset }: ErrorComponentProps) {
  const router = useRouter();

  return (
    <ErrorState
      layout="screen"
      title="Não conseguimos carregar esta tela"
      description={errorMessage(error)}
      supportCode={error instanceof ApiError ? error.supportCode : undefined}
      onRetry={() => {
        reset();
        void router.invalidate();
      }}
    />
  );
}

export function NotFound() {
  return (
    <ErrorState
      layout="screen"
      title="Página não encontrada"
      description="O endereço pode ter mudado ou o link está incompleto."
      icon={<CompassIcon />}
    >
      <ButtonLink to="/">Ir para o início</ButtonLink>
    </ErrorState>
  );
}
