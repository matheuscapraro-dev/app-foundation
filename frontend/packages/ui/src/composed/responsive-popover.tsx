import { cloneElement, lazy, Suspense, type ReactElement, type ReactNode } from "react";
import { Popover, PopoverContent, PopoverTrigger } from "@foundation/ui/components/popover";
import { useIsMobile } from "@foundation/ui/hooks/use-mobile";

// A gaveta (e a biblioteca de arrasto por trás dela) só é baixada no celular; é o mesmo pedaço da
// barra lateral do celular, que já começa a baixar quando a casca monta.
const PopoverDrawer = lazy(() =>
  import("@foundation/ui/composed/responsive-popover-drawer").then((module) => ({
    default: module.PopoverDrawer,
  })),
);

type ResponsivePopoverProps = {
  /** O botão que abre (vai no `render` do gatilho). */
  trigger: ReactElement;
  /** O que aparece dentro do botão. */
  triggerContent: ReactNode;
  /** O nome do que abre: título da gaveta no celular. */
  title: string;
  /** O texto do botão que fecha a gaveta no celular. */
  doneLabel?: string;
  align?: "start" | "center" | "end";
  children: ReactNode;
};

/**
 * Um painel que abre a partir de um botão (filtros, opções): balão ao lado do botão no monitor e
 * gaveta que sobe de baixo no celular, onde um balão comprido passa do fim da tela e fica atrás da
 * barra de navegação. O conteúdo é o mesmo nos dois; no celular ele ganha a largura toda.
 */
export function ResponsivePopover({
  trigger,
  triggerContent,
  title,
  doneLabel = "Pronto",
  align = "start",
  children,
}: ResponsivePopoverProps) {
  const isMobile = useIsMobile();

  if (isMobile) {
    return (
      // Enquanto a gaveta baixa, o botão já aparece no lugar (o toque espera o pedaço chegar).
      <Suspense fallback={cloneElement(trigger, {}, triggerContent)}>
        <PopoverDrawer trigger={trigger} triggerContent={triggerContent} title={title} doneLabel={doneLabel}>
          {children}
        </PopoverDrawer>
      </Suspense>
    );
  }

  return (
    <Popover>
      <PopoverTrigger render={trigger}>{triggerContent}</PopoverTrigger>
      <PopoverContent align={align} className="w-auto p-3">
        {children}
      </PopoverContent>
    </Popover>
  );
}
