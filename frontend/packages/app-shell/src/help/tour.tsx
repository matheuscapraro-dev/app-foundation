import { useEffect, useState } from "react";
import { Coachmark } from "@foundation/ui/composed/coachmark";
import { availableSteps, findAnchor } from "@foundation/app-shell/help/anchors";
import type { TourStep } from "@foundation/app-shell/help/model";

type TourProps = {
  steps: readonly TourStep[];
  /** O passeio acabou: `finished` quando a pessoa chegou ao último passo, `false` quando saiu antes ou nada estava na tela. */
  onEnd: (finished: boolean) => void;
};

/**
 * Conduz um passeio "Mostrar como": um balão por passo, apontando o elemento de verdade. Pula o que
 * não está na tela; sem nenhum passo à vista, acaba na hora (`onEnd(false)`), e quem chamou diz por
 * quê. No fim, o foco volta para onde estava.
 */
export function Tour({ steps, onEnd }: TourProps) {
  const [visible] = useState(() => availableSteps(steps));
  const [index, setIndex] = useState(0);
  const [returnFocus] = useState(() => document.activeElement);

  useEffect(() => {
    if (visible.length === 0) {
      onEnd(false);
    }
  }, [visible, onEnd]);

  useEffect(
    () => () => {
      if (returnFocus instanceof HTMLElement && returnFocus.isConnected) {
        returnFocus.focus();
      }
    },
    [returnFocus],
  );

  const step = visible[index];
  const anchor = step ? findAnchor(step.anchor) : null;
  if (!step || !anchor) {
    return null;
  }

  return (
    <Coachmark
      key={step.anchor}
      anchor={anchor}
      title={step.title}
      step={index + 1}
      total={visible.length}
      onBack={() => setIndex((current) => Math.max(0, current - 1))}
      onNext={() => {
        if (index + 1 >= visible.length) {
          onEnd(true);
        } else {
          setIndex(index + 1);
        }
      }}
      onClose={() => onEnd(false)}
    >
      {step.body}
    </Coachmark>
  );
}
