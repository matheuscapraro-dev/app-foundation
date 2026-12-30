import { useQuery } from "@tanstack/react-query";
import { PartyPopperIcon } from "lucide-react";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@foundation/ui/components/card";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { ErrorState } from "@foundation/ui/composed/error-state";
import { Page, PageHeader } from "@foundation/ui/composed/page";
import { setupProgressOptions } from "@foundation/app-shell/help/api";
import { SetupProgressBar, SetupStepList } from "@foundation/app-shell/help/setup-steps";

/**
 * Primeiros passos: o que falta para a empresa e para a pessoa usarem o app inteiro. Cada passo se
 * marca sozinho quando é feito de verdade (por aqui ou por outro caminho).
 */
export function SetupScreen() {
  const setup = useQuery(setupProgressOptions);
  const company = setup.data?.steps.filter((step) => step.scope === "Company") ?? [];
  const personal = setup.data?.steps.filter((step) => step.scope === "Personal") ?? [];

  return (
    <Page className="max-w-3xl">
      <PageHeader
        title="Primeiros passos"
        description="O que falta para usar o app inteiro. Cada passo se marca sozinho quando é feito."
      />
      {setup.isPending ? (
        <div className="flex flex-col gap-3" aria-label="Carregando os primeiros passos">
          <Skeleton className="h-24 w-full" />
          <Skeleton className="h-24 w-full" />
        </div>
      ) : setup.isError ? (
        <ErrorState
          title="Não deu para carregar os primeiros passos"
          description="Confira a conexão e tente de novo."
          onRetry={() => void setup.refetch()}
        />
      ) : (
        <div className="flex flex-col gap-6">
          <SetupProgressBar done={setup.data.done} total={setup.data.total} label="Tudo" />
          {setup.data.done === setup.data.total ? (
            <p className="flex items-center gap-2 text-sm text-muted-foreground">
              <PartyPopperIcon className="size-4" aria-hidden />
              Tudo pronto. A ajuda continua no botão ? do topo.
            </p>
          ) : null}
          {company.length > 0 ? (
            <Card>
              <CardHeader>
                <CardTitle>Da empresa</CardTitle>
                <CardDescription>Feitos uma vez, por quem administra, valem para todo mundo.</CardDescription>
              </CardHeader>
              <CardContent>
                <SetupStepList steps={company} />
              </CardContent>
            </Card>
          ) : null}
          {personal.length > 0 ? (
            <Card>
              <CardHeader>
                <CardTitle>Seus</CardTitle>
                <CardDescription>Do seu jeito de trabalhar: cada pessoa faz os dela.</CardDescription>
              </CardHeader>
              <CardContent>
                <SetupStepList steps={personal} />
              </CardContent>
            </Card>
          ) : null}
        </div>
      )}
    </Page>
  );
}
