import { Link } from "@tanstack/react-router";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@foundation/ui/components/card";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { FormAlert } from "@foundation/ui/composed/form";
import { FinishSignupForm } from "@foundation/app-shell/account/finish-signup-form";
import { errorMessage } from "@foundation/app-shell/http/errors";
import { authMethodLabel } from "@foundation/app-shell/identity/model";
import { usePendingSignup } from "@foundation/app-shell/identity/queries";

/** Depois do primeiro login pelo provedor de identidade, sem convite: falta o nome da empresa. */
export function SignupFinishScreen() {
  const pending = usePendingSignup();
  const who = pending.data ? (pending.data.email ?? pending.data.name) : null;

  return (
    <Card>
      <CardHeader>
        <CardTitle className="text-lg">Falta pouco</CardTitle>
        <CardDescription>
          {pending.data && who
            ? `Você entrou com ${authMethodLabel(pending.data.provider)} como ${who}. Agora, o nome da sua empresa.`
            : "Agora, o nome da sua empresa."}
        </CardDescription>
      </CardHeader>
      <CardContent className="grid gap-4">
        {pending.isPending ? (
          <Skeleton className="h-20 w-full" />
        ) : pending.isError ? (
          <>
            <FormAlert message={errorMessage(pending.error)} />
            <Link to="/login" className="text-sm font-medium text-primary underline-offset-4 hover:underline">
              Voltar para o login
            </Link>
          </>
        ) : (
          <FinishSignupForm />
        )}
      </CardContent>
    </Card>
  );
}
