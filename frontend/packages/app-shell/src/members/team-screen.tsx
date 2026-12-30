import { useQuery } from "@tanstack/react-query";
import { UserPlusIcon } from "lucide-react";
import { useState } from "react";
import type { Member, Role } from "@foundation/app-shell/identity/types";
import { Badge } from "@foundation/ui/components/badge";
import { Button } from "@foundation/ui/components/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@foundation/ui/components/card";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { Page, PageHeader } from "@foundation/ui/composed/page";
import { SelectBox } from "@foundation/ui/composed/select-box";
import { lazyOverlay } from "@foundation/app-shell/components/lazy-overlay";
import { QueryError } from "@foundation/app-shell/components/query-error";
import { useMe } from "@foundation/app-shell/identity/session";
import { ROLE_LABELS } from "@foundation/app-shell/identity/model";
import { formatDate } from "@foundation/app-shell/lib/dates";
import {
  invitationsOptions,
  membersOptions,
  useChangeMemberRole,
  useRemoveMember,
  useResendInvitation,
  useRevokeInvitation,
} from "@foundation/app-shell/identity/queries";
import { canManage, manageableRoles } from "@foundation/app-shell/identity/model";
import { Hint } from "@foundation/ui/composed/hint";

// A confirmação (e o diálogo por baixo dela) só é baixada quando alguém vai apagar.
const ConfirmDialog = lazyOverlay(() =>
  import("@foundation/ui/composed/confirm-dialog").then((module) => module.ConfirmDialog),
);

const InviteDialog = lazyOverlay(() =>
  import("@foundation/app-shell/members/invite-dialog").then((module) => module.InviteDialog),
);

/**
 * A equipe da empresa: quem está, com qual papel, e os convites ainda não aceitos. `roleDescriptions`
 * diz o que cada papel faz no app, para quem convida escolher.
 */
export function TeamScreen({ roleDescriptions }: { roleDescriptions?: Record<Role, string> }) {
  const me = useMe();
  const [inviting, setInviting] = useState(false);
  const roles = manageableRoles(me.role);

  return (
    <Page className="max-w-5xl">
      <PageHeader
        title="Equipe"
        description={`Quem trabalha em ${me.tenant.name} e o que cada um pode fazer.`}
        actions={
          // Desligado mas focável: a dica explica por quê, também para quem usa teclado.
          <Hint label={me.emailVerified ? undefined : "Confirme seu e-mail para convidar pessoas."}>
            <Button
              disabled={!me.emailVerified}
              focusableWhenDisabled
              onClick={() => setInviting(true)}
              onPointerEnter={InviteDialog.preload}
              onFocus={InviteDialog.preload}
            >
              <UserPlusIcon data-icon="inline-start" />
              Convidar
            </Button>
          </Hint>
        }
      />
      <MembersCard />
      <InvitationsCard />
      <InviteDialog
        open={inviting}
        onOpenChange={setInviting}
        roles={roles}
        roleDescriptions={roleDescriptions}
      />
    </Page>
  );
}

function MembersCard() {
  const me = useMe();
  const members = useQuery(membersOptions);
  const changeRole = useChangeMemberRole();
  const remove = useRemoveMember();
  const [removing, setRemoving] = useState<Member | null>(null);
  const roleItems = manageableRoles(me.role).map((role) => ({ value: role, label: ROLE_LABELS[role] }));

  return (
    <Card>
      <CardHeader>
        <CardTitle>Pessoas</CardTitle>
        <CardDescription>Só o dono mexe em donos, e a empresa sempre tem pelo menos um.</CardDescription>
      </CardHeader>
      <CardContent>
        {members.isPending ? (
          <Skeleton className="h-24 w-full" />
        ) : members.isError ? (
          <QueryError
            error={members.error}
            onRetry={() => void members.refetch()}
            title="Não foi possível carregar a equipe"
          />
        ) : (
          <ul className="divide-y rounded-lg border bg-card">
            {members.data.map((member) => {
              const editable = !member.isYou && canManage(me.role, member.role);
              return (
                <li key={member.userId} className="flex flex-wrap items-center gap-3 p-4">
                  <span className="grid min-w-0 flex-1 leading-tight">
                    <span className="truncate font-medium">
                      {member.name}
                      {member.isYou ? (
                        <span className="font-normal text-muted-foreground"> (você)</span>
                      ) : null}
                    </span>
                    {/* Em tela estreita o texto quebra de linha em vez de ser cortado. */}
                    <span className="text-xs [overflow-wrap:anywhere] text-muted-foreground @md/page:truncate">
                      {member.email} · desde {formatDate(member.joinedAt)}
                    </span>
                  </span>
                  {editable ? (
                    // Em tela estreita as ações descem para uma linha própria, sem espremer o nome.
                    <span className="flex basis-full items-center gap-2 @md/page:basis-auto">
                      <SelectBox
                        size="sm"
                        width="auto"
                        className="min-w-32"
                        aria-label={`Papel de ${member.name}`}
                        options={roleItems}
                        value={member.role}
                        disabled={changeRole.isPending}
                        onValueChange={(role) => {
                          if (role) changeRole.mutate({ userId: member.userId, role: role as Role });
                        }}
                      />
                      <Button size="sm" variant="outline" onClick={() => setRemoving(member)}>
                        Remover
                      </Button>
                    </span>
                  ) : (
                    <Badge variant="secondary">{ROLE_LABELS[member.role]}</Badge>
                  )}
                </li>
              );
            })}
          </ul>
        )}
      </CardContent>
      <ConfirmDialog
        open={removing !== null}
        onOpenChange={(open) => {
          if (!open) setRemoving(null);
        }}
        title={`Remover ${removing?.name ?? ""}?`}
        description="A pessoa perde o acesso a esta empresa na hora e sai das sessões abertas. A conta dela no provedor de identidade continua; para voltar, só com um convite novo."
        confirmLabel="Remover"
        destructive
        pending={remove.isPending}
        onConfirm={() => {
          if (removing) {
            remove.mutate(removing.userId, { onSuccess: () => setRemoving(null) });
          }
        }}
      />
    </Card>
  );
}

function InvitationsCard() {
  const invitations = useQuery(invitationsOptions);
  const resend = useResendInvitation();
  const revoke = useRevokeInvitation();

  if (invitations.isSuccess && invitations.data.length === 0) {
    return null;
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle>Convites pendentes</CardTitle>
        <CardDescription>Reenviar manda um link novo e invalida o anterior.</CardDescription>
      </CardHeader>
      <CardContent>
        {invitations.isPending ? (
          <Skeleton className="h-16 w-full" />
        ) : invitations.isError ? (
          <QueryError
            error={invitations.error}
            onRetry={() => void invitations.refetch()}
            title="Não foi possível carregar os convites"
          />
        ) : (
          <ul className="divide-y rounded-lg border bg-card">
            {invitations.data.map((invitation) => (
              <li key={invitation.id} className="flex flex-wrap items-center gap-3 p-4">
                <span className="grid min-w-0 flex-1 leading-tight">
                  <span className="truncate font-medium">{invitation.email}</span>
                  <span className="text-xs text-muted-foreground @md/page:truncate">
                    {ROLE_LABELS[invitation.role]} · convidado por {invitation.invitedByName} ·{" "}
                    {invitation.expired ? "vencido" : `vale até ${formatDate(invitation.expiresAt)}`}
                  </span>
                </span>
                {invitation.expired ? <Badge variant="outline">Vencido</Badge> : null}
                <span className="flex basis-full items-center gap-2 @md/page:basis-auto">
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={resend.isPending}
                    onClick={() => resend.mutate(invitation.id)}
                  >
                    Reenviar
                  </Button>
                  <Button
                    size="sm"
                    variant="ghost"
                    disabled={revoke.isPending}
                    onClick={() => revoke.mutate(invitation.id)}
                  >
                    Cancelar
                  </Button>
                </span>
              </li>
            ))}
          </ul>
        )}
      </CardContent>
    </Card>
  );
}
