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
import { useCentralIdentity } from "@foundation/app-shell/identity/queries";

/** Criar conta: a conta nasce no provedor de identidade; a empresa, aqui, logo depois. */
export function RegisterScreen({ description }: { description: string }) {
  const { isPending, central } = useCentralIdentity();

  return (
    <Card>
      <CardHeader>
        <CardTitle className="text-lg">Criar conta</CardTitle>
        <CardDescription>{description}</CardDescription>
      </CardHeader>
      <CardContent className="grid gap-4">
        {isPending || !central ? (
          <Skeleton className="h-24 w-full" />
        ) : (
          <CentralSignIn provider={central.provider} providerName={central.name} intent="signup" />
        )}
      </CardContent>
      <CardFooter className="justify-center text-sm text-muted-foreground">
        Já tem conta?&nbsp;
        <Link to="/login" className="font-medium text-primary underline-offset-4 hover:underline">
          Entrar
        </Link>
      </CardFooter>
    </Card>
  );
}
