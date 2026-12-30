// Peças do SelectBox usadas pela lista simples e pela lista com busca (que é baixada à parte).
import { useLayoutEffect, useRef, useState, type ReactNode } from "react";
import { Tooltip, TooltipContent, TooltipTrigger } from "@foundation/ui/components/tooltip";

export type SelectBoxOption<Value extends string = string> = {
  value: Value;
  label: string;
  /** Uma linha menor embaixo do nome (e-mail, o que a opção faz). Também entra na busca. */
  description?: string;
  /** Ícone ou bolinha de cor à esquerda; aparece também no gatilho. */
  icon?: ReactNode;
  disabled?: boolean;
  /** Título do grupo da opção; as opções ficam na ordem em que os grupos aparecem. */
  group?: string;
  /** Outras palavras que acham a opção na busca (sigla, nome antigo). */
  keywords?: string[];
};

export type OptionGroup<Value extends string> = {
  title: string | undefined;
  items: SelectBoxOption<Value>[];
};

export function TriggerText({
  option,
  placeholder,
}: {
  option: SelectBoxOption | null;
  placeholder: string;
}) {
  return (
    <span className="flex min-w-0 flex-1 items-center gap-2" data-placeholder={option ? undefined : ""}>
      {option?.icon ? <span className="flex shrink-0 text-muted-foreground">{option.icon}</span> : null}
      {option ? (
        <CutLabel text={option.label} />
      ) : (
        <span className="truncate text-muted-foreground">{placeholder}</span>
      )}
    </span>
  );
}

/**
 * O nome escolhido no gatilho fechado, numa linha. Quando não cabe e é cortado ("Aço Carbono …"),
 * parar o mouse em cima mostra o nome inteiro numa dica. O leitor de tela já lê o nome inteiro (o
 * corte é só visual) e no celular o nome inteiro aparece na lista aberta.
 */
function CutLabel({ text }: { text: string }) {
  const ref = useRef<HTMLSpanElement>(null);
  const [cut, setCut] = useState(false);

  useLayoutEffect(() => {
    const element = ref.current;
    if (!element) return;
    const measure = () => setCut(element.scrollWidth > element.clientWidth);
    measure();
    if (typeof ResizeObserver === "undefined") return;
    const observer = new ResizeObserver(measure);
    observer.observe(element);
    return () => observer.disconnect();
  }, [text]);

  return (
    <Tooltip disabled={!cut}>
      <TooltipTrigger render={<span ref={ref} className="truncate" data-cut={cut ? "" : undefined} />}>
        {text}
      </TooltipTrigger>
      <TooltipContent align="start" className="max-w-[min(28rem,calc(100vw-2rem))]">
        {text}
      </TooltipContent>
    </Tooltip>
  );
}

/** Uma opção na lista aberta: o nome inteiro, quebrando linha quando é longo (nunca cortado). */
export function OptionContent({ option }: { option: SelectBoxOption }) {
  return (
    <>
      {option.icon ? <span className="flex shrink-0 text-muted-foreground">{option.icon}</span> : null}
      <span className="grid min-w-0 flex-1">
        <span className="wrap-break-word">{option.label}</span>
        {option.description ? (
          <span className="text-xs wrap-break-word text-muted-foreground">{option.description}</span>
        ) : null}
      </span>
    </>
  );
}
