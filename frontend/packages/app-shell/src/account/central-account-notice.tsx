import { ExternalLinkIcon } from "lucide-react";
import { buttonVariants } from "@foundation/ui/components/button";
import { cn } from "@foundation/ui/lib/utils";
import type { CentralIdentity } from "@foundation/app-shell/identity/queries";

/**
 * Senha, passkeys, verificação em duas etapas e contas conectadas ficam na central da conta do
 * provedor de identidade, a mesma para todos os apps.
 */
export function CentralAccountNotice({ central }: { central: CentralIdentity }) {
  return (
    <div className="grid gap-3 text-sm">
      <p className="text-muted-foreground">
        Sua senha, passkeys, verificação em duas etapas e contas Google ou Microsoft ficam na central da conta
        do {central.name}, a mesma para todos os apps.
      </p>
      {central.accountUrl ? (
        <a
          href={central.accountUrl}
          target="_blank"
          rel="noreferrer"
          className={cn(buttonVariants({ variant: "outline" }), "justify-self-start")}
        >
          Abrir a central da conta
          <ExternalLinkIcon data-icon="inline-end" />
        </a>
      ) : null}
    </div>
  );
}
