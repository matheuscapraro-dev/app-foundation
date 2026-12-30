import { Dialog as DialogPrimitive } from "@base-ui/react/dialog";
import { BoxIcon, ChevronLeftIcon, ChevronRightIcon, MaximizeIcon, RulerIcon, XIcon } from "lucide-react";
import { useRef, type KeyboardEvent, type ReactNode } from "react";
import { Button } from "@foundation/ui/components/button";
import { ModelViewer } from "@foundation/ui/composed/model-viewer";
import { isMeasureEscape } from "@foundation/ui/lib/model-escape";
import { dialogMotion, overlayMotion } from "@foundation/ui/lib/motion";
import { cn } from "@foundation/ui/lib/utils";

/** Uma linha da ficha da peça: rótulo e valor ("Material", "Aço SAE 1045"). */
export type ModelFact = { label: string; value: string };

export type ModelViewerDialogItem = {
  /** Chave estável (o id da peça). */
  id: string;
  /** O nome da peça, no topo da janela. */
  title: string;
  /** Uma linha embaixo do nome (o nome do arquivo, por exemplo). */
  subtitle?: string;
  /** O modelo em `.glb`. Sem ele, a janela mostra só a imagem (`poster`): a peça que só tem desenho. */
  src?: string;
  /** O desenho da peça: a capa enquanto o 3D carrega, ou a própria imagem quando não há 3D. */
  poster?: string;
  /** A ficha ao lado da peça (medidas, como fabricar, preço). */
  facts?: readonly ModelFact[];
  /** O que mais o app quer mostrar embaixo da ficha (o que o desenho diz, um aviso). */
  details?: ReactNode;
};

type ModelViewerDialogProps = {
  items: readonly ModelViewerDialogItem[];
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** A peça mostrada. */
  index: number;
  onIndexChange: (index: number) => void;
  /** O título da ficha; o padrão é "Ficha da peça". */
  factsTitle?: string;
};

/**
 * As peças em 3D numa janela grande por cima da página: o visualizador ocupa quase a tela toda e, ao lado (embaixo,
 * no celular), a ficha da peça. As setas (botões ou ← →, fora do visualizador) passam para as outras peças sem fechar
 * a janela. Esc limpa a medida, se houver, e só depois fecha; clicar fora fecha.
 *
 * O visualizador é o `ModelViewer` de sempre: medir, cortar, transparência e tela cheia continuam lá dentro.
 */
export function ModelViewerDialog({
  items,
  open: wanted,
  onOpenChange,
  index,
  onIndexChange,
  factsTitle = "Ficha da peça",
}: ModelViewerDialogProps) {
  const open = wanted && items.length > 0;
  const position = Math.min(Math.max(index, 0), Math.max(items.length - 1, 0));
  const current = open ? items[position]! : null;
  const many = items.length > 1;
  const stage = useRef<HTMLDivElement | null>(null);

  const go = (step: number) => {
    const target = position + step;
    if (target >= 0 && target < items.length) onIndexChange(target);
  };

  const onKeyDown = (event: KeyboardEvent) => {
    if (!many || event.defaultPrevented) return;
    // Dentro do visualizador (vistas, listas) e em campos, as setas são de quem está ali.
    const target = event.target as Node;
    const own =
      stage.current?.contains(target) ||
      (target instanceof HTMLElement && target.closest("input, select, textarea, [role=radiogroup]"));
    if (own) return;
    if (event.key === "ArrowRight") {
      event.preventDefault();
      go(1);
    }
    if (event.key === "ArrowLeft") {
      event.preventDefault();
      go(-1);
    }
  };

  return (
    <DialogPrimitive.Root
      open={open}
      onOpenChange={(next, details) => {
        // O primeiro Esc é da medida na peça (o visualizador a limpa); o seguinte fecha a janela.
        if (!next && isMeasureEscape(details.event)) return;
        onOpenChange(next);
      }}
    >
      <DialogPrimitive.Portal>
        <DialogPrimitive.Backdrop className={cn("fixed inset-0 z-50 bg-black/60", overlayMotion)} />
        <DialogPrimitive.Popup
          onKeyDown={onKeyDown}
          className={cn(
            "fixed inset-0 z-50 flex flex-col overflow-hidden bg-background text-foreground shadow-xl outline-none sm:inset-4 sm:rounded-xl sm:ring-1 sm:ring-foreground/10 lg:inset-6",
            dialogMotion,
          )}
        >
          {current ? (
            <>
              <header className="flex items-center gap-2 border-b px-3 py-2 pt-[max(0.5rem,env(safe-area-inset-top))] sm:px-4">
                <div className="min-w-0 flex-1">
                  <DialogPrimitive.Title className="truncate font-heading text-base font-semibold">
                    {current.title}
                  </DialogPrimitive.Title>
                  {current.subtitle ? (
                    <DialogPrimitive.Description className="truncate text-xs text-muted-foreground">
                      {current.subtitle}
                    </DialogPrimitive.Description>
                  ) : null}
                </div>
                {many ? (
                  <>
                    <span
                      className="hidden shrink-0 text-sm text-muted-foreground tabular-nums sm:inline"
                      aria-live="polite"
                    >
                      {position + 1} de {items.length}
                    </span>
                    <Button
                      variant="outline"
                      size="icon"
                      aria-label="Peça anterior"
                      disabled={position === 0}
                      onClick={() => go(-1)}
                      className="pointer-coarse:size-10"
                    >
                      <ChevronLeftIcon />
                    </Button>
                    <Button
                      variant="outline"
                      size="icon"
                      aria-label="Próxima peça"
                      disabled={position === items.length - 1}
                      onClick={() => go(1)}
                      className="pointer-coarse:size-10"
                    >
                      <ChevronRightIcon />
                    </Button>
                  </>
                ) : null}
                <DialogPrimitive.Close
                  render={<Button variant="ghost" size="icon" className="pointer-coarse:size-10" />}
                >
                  <XIcon />
                  <span className="sr-only">Fechar</span>
                </DialogPrimitive.Close>
              </header>

              <div className="grid min-h-0 flex-1 overflow-y-auto overscroll-contain lg:grid-cols-[minmax(0,1fr)_22rem] lg:overflow-hidden">
                <div ref={stage} className="flex min-h-0 bg-muted/40 p-2 sm:p-3">
                  {current.src ? (
                    <ModelViewer
                      key={current.id}
                      src={current.src}
                      poster={current.poster}
                      title={current.title}
                      className="h-[62dvh] w-full rounded-lg border bg-background lg:h-full"
                    />
                  ) : current.poster ? (
                    <img
                      key={current.id}
                      src={current.poster}
                      alt={`Desenho de ${current.title}`}
                      className="h-[62dvh] w-full rounded-lg border bg-background object-contain p-4 lg:h-full"
                    />
                  ) : (
                    <p className="flex h-[40dvh] w-full items-center justify-center rounded-lg border border-dashed bg-background p-4 text-center text-sm text-muted-foreground lg:h-full">
                      Esta peça ainda não tem 3D nem desenho.
                    </p>
                  )}
                </div>
                <aside className="flex flex-col gap-4 border-t p-4 pb-[max(1rem,env(safe-area-inset-bottom))] lg:overflow-y-auto lg:border-t-0 lg:border-l">
                  {current.facts && current.facts.length > 0 ? (
                    <section aria-label={factsTitle} className="flex flex-col gap-2">
                      <h3 className="text-sm font-medium text-muted-foreground">{factsTitle}</h3>
                      <dl className="divide-y rounded-lg border bg-card text-sm">
                        {current.facts.map((fact) => (
                          <div
                            key={fact.label}
                            className="flex items-baseline justify-between gap-4 px-3 py-2"
                          >
                            <dt className="text-muted-foreground">{fact.label}</dt>
                            <dd className="text-right font-medium break-words tabular-nums">{fact.value}</dd>
                          </div>
                        ))}
                      </dl>
                    </section>
                  ) : null}
                  {current.details}
                  {current.src ? <ViewerTips /> : null}
                </aside>
              </div>
            </>
          ) : null}
        </DialogPrimitive.Popup>
      </DialogPrimitive.Portal>
    </DialogPrimitive.Root>
  );
}

/** Como usar o visualizador, sempre à vista: quem chega não precisa descobrir que clicar já mede. */
function ViewerTips() {
  const tips: [ReactNode, ReactNode][] = [
    [
      <BoxIcon key="icon" />,
      <>
        <span className="pointer-coarse:hidden">Arraste para girar; role para aproximar.</span>
        <span className="hidden pointer-coarse:inline">Arraste para girar; faça pinça para aproximar.</span>
      </>,
    ],
    [
      <RulerIcon key="icon" />,
      <>
        <span className="pointer-coarse:hidden">Clique</span>
        <span className="hidden pointer-coarse:inline">Toque</span> numa reta, num furo ou numa face para ver
        a medida na peça.
      </>,
    ],
    [<MaximizeIcon key="icon" />, "Use a tela cheia do visualizador para ver em detalhe."],
  ];
  return (
    <ul aria-label="Como usar" className="flex flex-col gap-2 rounded-lg border bg-muted/40 p-3 text-sm">
      {tips.map(([glyph, text], position) => (
        <li
          key={position}
          className="flex items-start gap-2 text-muted-foreground [&_svg]:mt-0.5 [&_svg]:size-4 [&_svg]:shrink-0 [&_svg]:text-primary"
        >
          {glyph}
          <span>{text}</span>
        </li>
      ))}
    </ul>
  );
}
