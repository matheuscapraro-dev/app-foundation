import type { ReactNode } from "react";
import { useLocation } from "@tanstack/react-router";
import { Badge } from "@foundation/ui/components/badge";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@foundation/ui/components/card";
import { Page, PageHeader } from "@foundation/ui/composed/page";
import { CentralAccountNotice } from "../account/central-account-notice";
import { SessionsList } from "../account/sessions-list";
import { ROLE_LABELS } from "../identity/model";
import { useCentralIdentity } from "../identity/queries";
import { useMe } from "../identity/session";
import { NotificationSettings } from "../notifications/notification-settings";

// As páginas de "Você" que todo app tem igual nas configurações (dentro do SettingsLayout): a conta e os avisos. A
// aparência fica no app, que conhece as preferências dele.

/** A conta: os dados de acesso, como se entra pelo provedor de identidade e onde a conta está aberta. */
export function AccountSettingsScreen() {
  const me = useMe();
  const { central } = useCentralIdentity();
  return (
    <Page className="max-w-6xl">
      <PageHeader
        title="Conta"
        description="Seus dados de acesso, como você entra e onde a conta está aberta."
      />

      {/* Em tela larga, os dados e as formas de entrar ficam lado a lado; as sessões, embaixo, com a largura toda. */}
      <div className="grid gap-4 @4xl/page:grid-cols-2 @4xl/page:gap-6">
        <Card>
          <CardHeader>
            <CardTitle>Seus dados</CardTitle>
          </CardHeader>
          <CardContent>
            <dl className="grid gap-4 text-sm @xl/page:grid-cols-2 @4xl/page:grid-cols-1 @6xl/page:grid-cols-2">
              <AccountField label="Nome">{me.name}</AccountField>
              <AccountField label="E-mail">
                {me.email} {me.emailVerified ? null : <Badge variant="outline">Não confirmado</Badge>}
              </AccountField>
              <AccountField label="Empresa">{me.tenant.name}</AccountField>
              <AccountField label="Papel">
                <Badge variant="secondary">{ROLE_LABELS[me.role]}</Badge>
              </AccountField>
            </dl>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Formas de entrar</CardTitle>
            <CardDescription>Pelo provedor de identidade, a mesma conta de todos os apps.</CardDescription>
          </CardHeader>
          <CardContent className="grid gap-4">
            {central ? <CentralAccountNotice central={central} /> : null}
          </CardContent>
        </Card>
      </div>

      <Card>
        <CardHeader>
          <CardTitle>Sessões abertas</CardTitle>
          <CardDescription>Onde sua conta está aberta agora, em todas as suas empresas.</CardDescription>
        </CardHeader>
        <CardContent>
          <SessionsList />
        </CardContent>
      </Card>
    </Page>
  );
}

/**
 * Os avisos: como a pessoa fica sabendo do que precisa da atenção dela. O link do e-mail ("escolher quais avisos
 * chegam por e-mail") chega com `#avisos` e cai no primeiro interruptor.
 */
export function NotificationSettingsScreen() {
  const me = useMe();
  const hash = useLocation({ select: (location) => location.hash });
  return (
    <Page className="max-w-3xl">
      <PageHeader
        title="Avisos"
        description="Como você fica sabendo do que precisa da sua atenção. No app, os avisos chegam sempre no sino."
      />
      <Card>
        <CardContent>
          <NotificationSettings email={me.email} focusOnArrival={hash === "avisos"} />
        </CardContent>
      </Card>
    </Page>
  );
}

function AccountField({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="grid gap-1">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="min-w-0 truncate font-medium">{children}</dd>
    </div>
  );
}
