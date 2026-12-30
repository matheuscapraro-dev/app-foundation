import { useQuery } from "@tanstack/react-query";
import { XIcon } from "lucide-react";
import { Button } from "@foundation/ui/components/button";
import { Card, CardAction, CardContent, CardHeader, CardTitle } from "@foundation/ui/components/card";
import { helpStateOptions, setupProgressOptions, useUpdateHelpState } from "@foundation/app-shell/help/api";
import { useHelpContent } from "@foundation/app-shell/help/content";
import { SetupProgressBar, SetupStepList, StepLink } from "@foundation/app-shell/help/setup-steps";

/** Quantos passos que faltam o cartão mostra (os que a pessoa pode fazer vêm primeiro). */
const SHOWN = 2;

/**
 * O cartão de primeiros passos do início: a única peça da ajuda que aparece sem a pessoa pedir, e só
 * enquanto falta algo. Fechado, não volta (os passos continuam na tela de primeiros passos).
 * Carregando ou com erro, não ocupa espaço: o início é o painel do dia, não a ajuda.
 */
export function SetupCard() {
  const { setupPath } = useHelpContent();
  const state = useQuery(helpStateOptions);
  const setup = useQuery({ ...setupProgressOptions, enabled: state.data?.setupCardDismissed === false });
  const update = useUpdateHelpState();

  if (!state.data || state.data.setupCardDismissed || !setup.data || setup.data.done === setup.data.total) {
    return null;
  }

  const pending = setup.data.steps
    .filter((step) => !step.done)
    .sort((left, right) => Number(right.canDo) - Number(left.canDo))
    .slice(0, SHOWN);

  return (
    <Card size="sm" role="region" aria-label="Primeiros passos">
      <CardHeader>
        <CardTitle>Primeiros passos</CardTitle>
        <CardAction>
          <Button
            variant="ghost"
            size="icon-sm"
            aria-label="Fechar os primeiros passos"
            onClick={() => update.mutate({ dismissSetupCard: true })}
          >
            <XIcon />
          </Button>
        </CardAction>
      </CardHeader>
      <CardContent className="flex flex-col gap-4">
        <SetupProgressBar done={setup.data.done} total={setup.data.total} label="Para usar o app inteiro" />
        <SetupStepList steps={pending} />
        <StepLink href={setupPath} variant="link" className="self-start px-0">
          Ver todos os passos
        </StepLink>
      </CardContent>
    </Card>
  );
}
