import { WifiOffIcon } from "lucide-react";
import { ApiError, errorMessage } from "@foundation/app-shell/http/errors";
import { ErrorState } from "@foundation/ui/composed/error-state";

/** Estado de erro para uma lista ou bloco que não conseguiu carregar da API, com "tentar de novo". */
export function QueryError({
  error,
  onRetry,
  title,
}: {
  error: unknown;
  onRetry: () => void;
  title: string;
}) {
  return (
    <ErrorState
      title={title}
      description={errorMessage(error)}
      supportCode={error instanceof ApiError ? error.supportCode : undefined}
      onRetry={onRetry}
      icon={<WifiOffIcon />}
    />
  );
}
