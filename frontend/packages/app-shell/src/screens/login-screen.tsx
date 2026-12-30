import { Link } from "@tanstack/react-router";
import {
  Card,
  CardContent,
  CardDescription,
  CardFooter,
  CardHeader,
  CardTitle,
} from "@foundation/ui/components/card";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { CentralSignIn } from "@foundation/app-shell/account/central-sign-in";
import {
  redirectErrorMessage,
  safeRedirectPath,
  type LoginSearch,
} from "@foundation/app-shell/identity/model";
import { useCentralIdentity } from "@foundation/app-shell/identity/queries";

const REASON_NOTICES = {
  expired: "Sua sessão terminou. Entre de novo para continuar.",
  signed_out: "Você saiu.",
} as const;

/**
 * Entrar: vai sozinho para o provedor de identidade (com a sessão de lá viva, a pessoa nem vê login).
 * `description` é a frase do app enquanto o provedor ainda não carregou ("Acesse o CRM da sua empresa.").
 */
export function LoginScreen({ search, description }: { search: LoginSearch; description: string }) {
  const redirectTo = safeRedirectPath(search.redirect);
  const { isPending, central } = useCentralIdentity();
  const notice = search.reason ? REASON_NOTICES[search.reason] : undefined;

  return (
    <Card>
      <CardHeader>
        <CardTitle className="text-lg">Entrar</CardTitle>
        <CardDescription>
          {central ? `Sua conta é a mesma em todos os apps: entre com o ${central.name}.` : description}
        </CardDescription>
      </CardHeader>
      <CardContent className="grid gap-4">
        {isPending || !central ? (
          <Skeleton className="h-24 w-full" />
        ) : (
          <CentralSignIn
            provider={central.provider}
            providerName={central.name}
            returnTo={redirectTo}
            // Quem acabou de sair, ou teve a sessão encerrada (saiu em outro app), fica aqui: voltar ao
            // provedor na hora entraria de novo sozinho, de surpresa ou em ciclo.
            stopReason={redirectErrorMessage(search.error) ?? notice}
            stopIsError={Boolean(search.error)}
          />
        )}
      </CardContent>
      <CardFooter className="justify-center text-sm text-muted-foreground">
        Sua empresa ainda não usa?&nbsp;
        <Link to="/register" className="font-medium text-primary underline-offset-4 hover:underline">
          Criar conta
        </Link>
      </CardFooter>
    </Card>
  );
}
