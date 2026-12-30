import { Card, CardContent } from "@foundation/ui/components/card";
import { FormAlert } from "@foundation/ui/composed/form";
import { AcceptInvitation } from "@foundation/app-shell/members/accept-invitation";

/** O link do convite. Funciona logado (entra com a conta atual) ou não (cria conta ou entra). */
export function InviteScreen({
  token,
  error,
  signedInAs,
}: {
  token: string | undefined;
  error?: string;
  /** O e-mail de quem está logado neste navegador, ou `null`. */
  signedInAs: string | null;
}) {
  return (
    <Card>
      {token ? (
        <AcceptInvitation token={token} signedInAs={signedInAs} error={error} />
      ) : (
        <CardContent>
          <FormAlert message="Este link de convite está incompleto. Abra de novo o link do e-mail." />
        </CardContent>
      )}
    </Card>
  );
}
