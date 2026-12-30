import { useEffect, useRef } from "react";
import { buttonVariants } from "@foundation/ui/components/button";
import { Spinner } from "@foundation/ui/components/spinner";
import { FormAlert } from "@foundation/ui/composed/form";
import { cn } from "@foundation/ui/lib/utils";
import { leaveApp } from "@foundation/app-shell/lib/navigation";
import { externalLoginUrl } from "@foundation/app-shell/identity/client";

/**
 * Entrada com a identidade do ecossistema: o app não tem tela de login própria, leva direto ao
 * provedor (que volta sem clique se a pessoa já entrou em outro app). Com `stopReason` (um erro
 * na volta do provedor, ou quem acabou de sair), fica parado mostrando o motivo: seguir direto
 * entraria num ciclo de redirecionamentos ou entraria de novo sozinho; o botão então pergunta com
 * qual conta entrar, para não voltar calado à conta que acabou de sair (ou que não tem acesso).
 */
export function CentralSignIn({
  provider,
  providerName,
  returnTo,
  stopReason,
  stopIsError = true,
  intent,
}: {
  provider: string;
  providerName: string;
  returnTo?: string;
  stopReason?: string;
  stopIsError?: boolean;
  intent?: "signup";
}) {
  const url = externalLoginUrl(provider, { returnTo, intent });
  const chooseUrl = intent ? url : externalLoginUrl(provider, { returnTo, intent: "switch" });
  const left = useRef(false);

  useEffect(() => {
    if (!stopReason && !left.current) {
      left.current = true;
      leaveApp(url);
    }
  }, [stopReason, url]);

  return (
    <div className="grid gap-4">
      {stopReason ? (
        <FormAlert message={stopReason} tone={stopIsError ? "error" : "info"} />
      ) : (
        <p className="flex items-center gap-2 text-sm text-muted-foreground">
          <Spinner aria-hidden="true" />
          Levando você para o {providerName}…
        </p>
      )}
      <a href={stopReason ? chooseUrl : url} className={cn(buttonVariants({ size: "lg" }), "w-full")}>
        {intent === "signup" ? `Criar conta no ${providerName}` : `Entrar com ${providerName}`}
      </a>
    </div>
  );
}
