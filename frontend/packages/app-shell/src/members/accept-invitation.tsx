import { useQuery } from "@tanstack/react-query";
import { Link, useRouter } from "@tanstack/react-router";
import { Button, buttonVariants } from "@foundation/ui/components/button";
import { CardContent, CardDescription, CardHeader, CardTitle } from "@foundation/ui/components/card";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { FormAlert } from "@foundation/ui/composed/form";
import { cn } from "@foundation/ui/lib/utils";
import { externalLoginUrl } from "@foundation/app-shell/identity/client";
import { ROLE_LABELS } from "@foundation/app-shell/identity/model";
import { redirectErrorMessage } from "@foundation/app-shell/identity/model";
import { errorMessage } from "@foundation/app-shell/http/errors";
import {
  invitationPreviewOptions,
  useAcceptInvitation,
  useCentralIdentity,
  type CentralIdentity,
} from "@foundation/app-shell/identity/queries";

/**
 * A tela do link do convite. Quem está logado com o e-mail convidado aceita com a conta atual; quem
 * não está entra (ou cria a conta) no provedor de identidade, com o e-mail convidado já preenchido, e volta com o
 * convite aceito. Logado com outro e-mail, a tela avisa e oferece entrar com a conta convidada, para o
 * convite não ir parar, sem querer, na conta que estava aberta.
 */
export function AcceptInvitation({
  token,
  signedInAs,
  error,
}: {
  token: string;
  /** O e-mail de quem está logado neste navegador, ou `null`. */
  signedInAs: string | null;
  /** Código de erro que voltou do login pelo provedor de identidade. */
  error?: string;
}) {
  const preview = useQuery(invitationPreviewOptions(token));
  const identity = useCentralIdentity();

  if (preview.isPending || !identity.central) {
    return (
      <CardContent>
        <Skeleton className="h-32 w-full" />
      </CardContent>
    );
  }

  if (preview.isError) {
    return (
      <>
        <CardHeader>
          <CardTitle className="text-lg">Convite indisponível</CardTitle>
          <CardDescription>{errorMessage(preview.error)}</CardDescription>
        </CardHeader>
        <CardContent>
          <Link to="/login" className="text-sm font-medium text-primary underline-offset-4 hover:underline">
            Ir para o login
          </Link>
        </CardContent>
      </>
    );
  }

  const invitation = preview.data;
  return (
    <>
      <CardHeader>
        <CardTitle className="text-lg">Entrar na {invitation.companyName}</CardTitle>
        <CardDescription>
          {invitation.invitedByName} convidou{" "}
          <span className="[overflow-wrap:anywhere]">{invitation.email}</span> para a equipe, como{" "}
          {ROLE_LABELS[invitation.role].toLowerCase()}.
        </CardDescription>
      </CardHeader>
      <CardContent className="grid gap-4">
        <FormAlert message={redirectErrorMessage(error)} />
        {signedInAs === null ? (
          <AcceptWithCentral token={token} email={invitation.email} central={identity.central} />
        ) : sameEmail(signedInAs, invitation.email) ? (
          <AcceptAsSignedIn token={token} />
        ) : (
          <AcceptFromAnotherAccount
            token={token}
            invitedEmail={invitation.email}
            signedInAs={signedInAs}
            central={identity.central}
          />
        )}
      </CardContent>
    </>
  );
}

const sameEmail = (a: string, b: string) => a.trim().toLowerCase() === b.trim().toLowerCase();

function AcceptAsSignedIn({
  token,
  label = "Aceitar convite",
  variant,
}: {
  token: string;
  label?: string;
  variant?: "outline";
}) {
  const router = useRouter();
  const accept = useAcceptInvitation();

  return (
    <div className="grid gap-3">
      <FormAlert message={accept.isError ? errorMessage(accept.error) : undefined} />
      <Button
        size="lg"
        variant={variant}
        disabled={accept.isPending}
        onClick={() =>
          accept.mutate(token, {
            onSuccess: async () => router.navigate({ to: "/" }).then(() => router.invalidate()),
          })
        }
      >
        {label}
      </Button>
    </div>
  );
}

/** Logado com outro e-mail: o caminho principal é entrar com a conta convidada (escolhendo-a no provedor). */
function AcceptFromAnotherAccount({
  token,
  invitedEmail,
  signedInAs,
  central,
}: {
  token: string;
  invitedEmail: string;
  signedInAs: string;
  central: CentralIdentity;
}) {
  return (
    <div className="grid gap-3 text-sm">
      <FormAlert
        tone="info"
        message={`Este convite é para ${invitedEmail}, e você está com a conta ${signedInAs}.`}
      />
      <a
        href={externalLoginUrl(central.provider, {
          invite: token,
          loginHint: invitedEmail,
          intent: "switch",
        })}
        className={cn(buttonVariants({ size: "lg" }), "w-full")}
      >
        Entrar como {invitedEmail}
      </a>
      <AcceptAsSignedIn token={token} label={`Aceitar com ${signedInAs}`} variant="outline" />
    </div>
  );
}

/** A conta vive no provedor de identidade: a pessoa entra (ou cria a conta) lá e volta com o convite aceito. */
function AcceptWithCentral({
  token,
  email,
  central,
}: {
  token: string;
  email: string;
  central: CentralIdentity;
}) {
  return (
    <div className="grid gap-3 text-sm">
      <p>
        Entre com o {central.name} para aceitar. Se ainda não tem conta, você cria uma lá, com {email}.
      </p>
      <a
        href={externalLoginUrl(central.provider, { invite: token, loginHint: email })}
        className={cn(buttonVariants({ size: "lg" }), "w-full")}
      >
        Entrar com {central.name} e aceitar
      </a>
    </div>
  );
}
