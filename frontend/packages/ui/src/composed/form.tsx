import { CircleAlertIcon, InfoIcon } from "lucide-react";
import type { ComponentProps } from "react";
import { Alert, AlertDescription } from "@foundation/ui/components/alert";
import { Button } from "@foundation/ui/components/button";
import { Spinner } from "@foundation/ui/components/spinner";
import { cn } from "@foundation/ui/lib/utils";

/** Mensagem no topo de um formulário: erro geral (não ligado a um campo) ou aviso. */
export function FormAlert({
  message,
  tone = "error",
}: {
  message: string | undefined;
  tone?: "error" | "info";
}) {
  if (!message) {
    return null;
  }

  return (
    <Alert variant={tone === "error" ? "destructive" : "default"}>
      {tone === "error" ? <CircleAlertIcon /> : <InfoIcon />}
      <AlertDescription>{message}</AlertDescription>
    </Alert>
  );
}

/**
 * Botão de envio que trava e mostra progresso enquanto a operação roda (evita envio duplo). O
 * progresso toma o lugar do texto, sem o botão mudar de largura nem o rodapé pular.
 */
export function SubmitButton({
  pending,
  children,
  className,
  ...props
}: ComponentProps<typeof Button> & { pending: boolean }) {
  return (
    <Button
      type="submit"
      disabled={pending}
      aria-busy={pending}
      className={cn("relative", className)}
      {...props}
    >
      <span className={cn("contents", pending && "invisible")}>{children}</span>
      {pending ? <Spinner className="absolute inset-0 m-auto" /> : null}
    </Button>
  );
}
