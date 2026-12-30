import { buttonVariants } from "@foundation/ui/components/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@foundation/ui/components/card";
import { cn } from "@foundation/ui/lib/utils";
import { externalLoginUrl } from "@foundation/app-shell/identity/client";
import { useCentralIdentity } from "@foundation/app-shell/identity/queries";

/**
 * Quem entrou pelo provedor de identidade mas não está em nenhuma empresa daqui (e não pode criar uma). Não é
 * erro: a conta está certa, só falta o convite de quem administra a empresa. Ou a pessoa entrou com a
 * conta errada: daqui ela escolhe outra no provedor, sem voltar calada para esta.
 */
export function NoAccessScreen() {
  const { central } = useCentralIdentity();

  return (
    <Card>
      <CardHeader>
        <CardTitle className="text-lg">Você ainda não tem acesso</CardTitle>
        <CardDescription>
          Sua conta está ativa, mas ainda não faz parte de nenhuma empresa aqui. Peça um convite a quem
          administra a sua empresa: o link do convite traz você direto para dentro.
        </CardDescription>
      </CardHeader>
      <CardContent className="grid gap-3">
        {central ? (
          <a
            href={externalLoginUrl(central.provider, { intent: "switch" })}
            className={cn(buttonVariants({ size: "lg" }), "w-full")}
          >
            Entrar com outra conta
          </a>
        ) : null}
        {central?.homeUrl ? (
          <a
            href={central.homeUrl}
            className={cn(buttonVariants({ variant: "outline", size: "lg" }), "w-full")}
          >
            Ver meus apps
          </a>
        ) : null}
        <p className="text-sm text-muted-foreground">
          Já recebeu o convite? Abra o link do e-mail neste navegador.
        </p>
      </CardContent>
    </Card>
  );
}
