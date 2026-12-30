import { UserPlusIcon } from "lucide-react";
import { Link } from "@tanstack/react-router";
import { buttonVariants } from "@foundation/ui/components/button";
import { manageableRoles } from "@foundation/app-shell/identity/model";
import { useMe } from "@foundation/app-shell/identity/session";

/** O que o "@" diz quando só quem escreve está na equipe: não há a quem marcar, e como mudar isso. */
export function NoOneToMentionNotice() {
  const me = useMe();
  const canInvite = manageableRoles(me.role).length > 0;

  return (
    <div className="grid gap-2">
      <p className="font-medium">Ainda não há ninguém para marcar</p>
      <p className="text-muted-foreground">
        {canInvite
          ? "Por enquanto só você está na equipe. Quando outras pessoas entrarem, o @ chama cada uma e ela recebe um aviso."
          : "Por enquanto só você está na equipe. Peça a quem administra a empresa para convidar as outras pessoas."}
      </p>
      {canInvite ? (
        <Link
          to="/team"
          className={buttonVariants({ size: "sm", variant: "outline", className: "justify-self-start" })}
        >
          <UserPlusIcon data-icon="inline-start" />
          Convidar pessoas
        </Link>
      ) : null}
    </div>
  );
}
