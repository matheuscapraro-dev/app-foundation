import { ExternalLinkIcon, MailWarningIcon } from "lucide-react";
import { Alert, AlertAction, AlertDescription, AlertTitle } from "@foundation/ui/components/alert";
import { buttonVariants } from "@foundation/ui/components/button";
import { useCentralIdentity } from "@foundation/app-shell/identity/queries";
import { useMe } from "@foundation/app-shell/identity/session";

/**
 * Faixa no topo da área logada enquanto o provedor de identidade não confirmou o e-mail. O app funciona; só o que
 * fala com o mundo de fora (convidar pessoas, por exemplo) espera a confirmação, que é feita lá.
 */
export function EmailVerificationBanner() {
  const me = useMe();
  const { central } = useCentralIdentity();

  if (me.emailVerified) {
    return null;
  }

  return (
    <div className="px-4 pt-4 md:px-6">
      <Alert>
        <MailWarningIcon />
        <AlertTitle>Confirme seu e-mail</AlertTitle>
        <AlertDescription>
          Confirme <span className="[overflow-wrap:anywhere]">{me.email}</span> na sua conta do provedor de
          identidade e entre de novo. Até lá, você não consegue convidar pessoas para a equipe.
        </AlertDescription>
        {central?.accountUrl ? (
          <AlertAction>
            <a
              href={central.accountUrl}
              target="_blank"
              rel="noreferrer"
              className={buttonVariants({ size: "sm", variant: "outline" })}
            >
              Minha conta
              <ExternalLinkIcon data-icon="inline-end" />
            </a>
          </AlertAction>
        ) : null}
      </Alert>
    </div>
  );
}
