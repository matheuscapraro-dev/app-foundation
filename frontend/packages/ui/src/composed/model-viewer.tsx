import { useCallback, useEffect, useId, useMemo, useRef, useState } from "react";
import { Dialog } from "@base-ui/react/dialog";
import { Spinner } from "@foundation/ui/components/spinner";
import { ErrorState } from "@foundation/ui/composed/error-state";
import { AxesIndicator } from "@foundation/ui/composed/model-viewer-axes";
import { HoleList } from "@foundation/ui/composed/model-viewer-hole-list";
import { HoverLabel, MeasureOverlay, ReadoutCard } from "@foundation/ui/composed/model-viewer-readout";
import { useModelSelection } from "@foundation/ui/composed/model-viewer-selection";
import { ModelViewerToolbar, type ViewerLook } from "@foundation/ui/composed/model-viewer-toolbar";
import { isMeasureEscape } from "@foundation/ui/lib/model-escape";
import { holeGroups } from "@foundation/ui/lib/model-holes";
import type { ModelView } from "@foundation/ui/lib/model-view";
import { cn } from "@foundation/ui/lib/utils";
import type { ModelScene, SceneColors } from "@foundation/ui/composed/model-viewer-scene";

type ModelViewerProps = {
  /** O modelo em glTF binário (`.glb`), como o `model.glb` do motor de análise 3D. */
  src: string;
  /** O que é a peça, para leitores de tela (ex.: o nome do arquivo). */
  title: string;
  /** Imagem mostrada enquanto o modelo carrega e quando o aparelho não desenha 3D (o `drawing.svg`). */
  poster?: string;
  /** Altura e largura vêm de quem usa (ex.: `aspect-[4/3]` ou `h-80`); o padrão é 4:3. */
  className?: string;
};

type Status = "loading" | "ready" | "error" | "unsupported";

const plainLook: ViewerLook = { edges: true, xray: false, cut: null };

/**
 * A peça em 3D: arrastar gira, a roda (ou o pinça) aproxima, botão direito (ou dois dedos) move. Vistas
 * prontas (isométrica, frente, topo, lateral), o botão de enquadrar e o de mostrar as arestas.
 *
 * Clicar já é medir: a face, aresta, furo ou canto sob o cursor fica em destaque, e o clique abre um
 * cartão com a medida que importa (Ø do furo, comprimento da aresta, largura × altura da face...).
 * Shift + clique (ou "Medir até outro", no celular) num segundo elemento mede entre os dois: distância
 * entre faces paralelas, entre eixos de furos, ângulo. Esc ou clicar no vazio limpa. As medidas vêm do
 * mapa da peça gravado pelo motor; num modelo sem mapa, são aproximadas e o cartão avisa.
 *
 * Para olhar melhor: cortar a peça num plano (X, Y ou Z do arquivo), deixá-la transparente, a lista dos
 * furos agrupados (escolher um destaca o furo) e a tela cheia. Os eixos do arquivo ficam no canto.
 *
 * O three.js só é baixado quando o visualizador aparece. Sem WebGL, fica a imagem (`poster`) com o aviso.
 */
export function ModelViewer({ src, title, poster, className }: ModelViewerProps) {
  const host = useRef<HTMLDivElement | null>(null);
  // O lugar do desenho muda com a tela cheia; a cena vai junto (attach), sem recarregar a peça.
  const [hostElement, setHostElement] = useState<HTMLDivElement | null>(null);
  const hostRef = useCallback((element: HTMLDivElement | null) => {
    host.current = element;
    setHostElement(element);
  }, []);
  const scene = useRef<ModelScene | null>(null);
  const [webgl] = useState(canUseWebGL);
  const [view, setView] = useState<ModelView>("iso");
  const [look, setLook] = useState<ViewerLook>(plainLook);
  const [holesOpen, setHolesOpen] = useState(false);
  const [edgesOnly, setEdgesOnly] = useState(false);
  const [expanded, setExpanded] = useState(false);
  const [attempt, setAttempt] = useState(0);
  // O resultado vale para um modelo e uma tentativa: trocar de arquivo ou tentar de novo volta a "carregando".
  const request = `${attempt}:${src}`;
  const [result, setResult] = useState<{ request: string; scene: ModelScene | null } | null>(null);
  const status: Status = !webgl
    ? "unsupported"
    : result?.request === request
      ? result.scene
        ? "ready"
        : "error"
      : "loading";
  const helpId = useId();
  const selection = useModelSelection(status === "ready" ? result!.scene : null, { edges: edgesOnly });

  useEffect(() => {
    const element = host.current;
    if (!element || !webgl) return;
    const controller = new AbortController();
    let created: ModelScene | null = null;
    import("@foundation/ui/composed/model-viewer-scene")
      .then(({ createModelScene }) => createModelScene(element, src, themeColors(element), controller.signal))
      .then((ready) => {
        if (controller.signal.aborted) {
          ready.dispose();
          return;
        }
        created = ready;
        scene.current = ready;
        setView("iso");
        setLook(plainLook);
        setHolesOpen(false);
        setEdgesOnly(false);
        setResult({ request, scene: ready });
      })
      .catch(() => {
        if (!controller.signal.aborted) setResult({ request, scene: null });
      });

    // Troca de tema (a classe "dark" no documento): as cores da peça acompanham os tokens.
    const theme = new MutationObserver(() => created?.setColors(themeColors(element)));
    theme.observe(document.documentElement, { attributes: true, attributeFilter: ["class", "data-theme"] });

    return () => {
      controller.abort();
      theme.disconnect();
      created?.dispose();
      scene.current = null;
    };
  }, [src, request, webgl]);

  const choose = (next: ModelView) => {
    setView(next);
    scene.current?.setView(next);
  };

  const changeLook = (next: ViewerLook) => {
    const current = scene.current;
    if (current) {
      if (next.edges !== look.edges) current.setEdges(next.edges);
      if (next.xray !== look.xray) current.setXray(next.xray);
      if (next.cut !== look.cut) current.setCut(next.cut);
    }
    setLook(next);
  };

  const ready = status === "ready";
  const readyScene = ready ? result!.scene! : null;

  useEffect(() => {
    if (!hostElement || !readyScene) return;
    readyScene.attach(hostElement);
    const resize = new ResizeObserver(() => readyScene.resize());
    resize.observe(hostElement);
    return () => resize.disconnect();
  }, [hostElement, readyScene]);

  // Tela cheia: uma camada própria por cima da página (um diálogo), e não o próprio visualizador esticado:
  // dentro de uma janela ou painel que desliza, "fixed" fica preso à caixa deles e a peça encolhia. A
  // página não rola por baixo; Esc sai, depois de limpar a medida, se houver.
  const idle = selection.count === 0 && !selection.awaiting;
  const summary = readyScene?.summary;
  const readout = selection.readout;
  // A medida também vai escrita na peça; o "ponto" de um modelo sem mapa (três coordenadas) fica só no cartão.
  const label =
    readout && readout.title !== "Ponto" ? `${readout.approximate ? "≈ " : ""}${readout.value}` : undefined;
  const groups = useMemo(() => holeGroups(readyScene?.data ?? null), [readyScene]);

  const viewer = (
    <>
      {/* A peça e, quando o visualizador é estreito, o cartão da medida logo abaixo dela (nunca por cima). */}
      <div className="@container/viewer relative flex min-h-48 flex-1 flex-col gap-2">
        <div
          className="@container relative min-h-48 flex-1 overflow-hidden rounded-xl border bg-muted/30 text-foreground"
          {...(ready ? selection.handlers : {})}
        >
          <div
            ref={hostRef}
            role="img"
            aria-label={`Modelo 3D de ${title}`}
            aria-describedby={ready ? helpId : undefined}
            className={cn("absolute inset-0", !ready && "invisible", selection.hovering && "cursor-pointer")}
          />
          {readyScene ? (
            <>
              <AxesIndicator scene={readyScene} />
              <MeasureOverlay
                from={selection.from}
                to={selection.to}
                point={selection.marker}
                label={label}
              />
              <HoverLabel hover={selection.hover} />
              {holesOpen && groups.length > 0 ? (
                <HoleList
                  groups={groups}
                  selected={selection.selectedHole}
                  onSelect={(hole) =>
                    selection.select({ kind: "hole", hole, point: readyScene.data!.holes[hole]!.axisOrigin })
                  }
                  onClose={() => setHolesOpen(false)}
                />
              ) : (
                <div className="pointer-events-none absolute top-2 left-2 grid max-w-[calc(100%-1rem)] gap-0.5 text-xs text-muted-foreground @md:max-w-[calc(100%-18rem)]">
                  {summary ? (
                    <p className="w-fit rounded-md bg-background/80 px-2 py-0.5 tabular-nums">{summary}</p>
                  ) : null}
                  {!readyScene.data ? (
                    // Sem o mapa não há reta, círculo nem face para escolher: só pontos soltos na malha.
                    <p className="w-fit rounded-md bg-background/80 px-2 py-0.5">
                      Medidas aproximadas: a peça foi analisada antes das medidas exatas.
                    </p>
                  ) : idle ? (
                    <p className="w-fit rounded-md bg-background/80 px-2 py-0.5">
                      <span className="pointer-coarse:hidden">Clique</span>
                      <span className="hidden pointer-coarse:inline">Toque</span> numa reta, círculo ou face
                      para ver a medida
                    </p>
                  ) : null}
                </div>
              )}
              <p className="sr-only" aria-live="polite">
                {selection.readout ? `${selection.readout.title}: ${selection.readout.value}` : ""}
              </p>
            </>
          ) : null}
          {!ready && poster ? (
            // O desenho vem com traço preto; no tema escuro, invertido para continuar legível.
            <img
              src={poster}
              alt=""
              className="absolute inset-0 size-full object-contain p-6 opacity-60 dark:invert"
            />
          ) : null}
          {status === "loading" ? (
            <div className="absolute inset-0 flex items-center justify-center">
              <Spinner className="size-6" aria-label="Carregando o modelo 3D" />
            </div>
          ) : null}
          {status === "error" ? (
            <div className="absolute inset-0 flex items-center justify-center bg-background/80 p-4">
              <ErrorState
                title="Não foi possível abrir o modelo"
                description="O arquivo da peça não carregou. Verifique a conexão e tente de novo."
                onRetry={() => setAttempt((value) => value + 1)}
              />
            </div>
          ) : null}
          {status === "unsupported" ? (
            <p className="absolute inset-x-0 bottom-0 bg-background/90 p-3 text-center text-sm text-muted-foreground">
              Este aparelho não mostra modelos 3D{poster ? "; esta é a vista isométrica da peça" : ""}.
            </p>
          ) : null}
        </div>
        {readyScene ? (
          <ReadoutCard
            readout={selection.readout}
            awaiting={selection.awaiting}
            measuring={selection.count > 1}
            onMeasure={selection.startMeasure}
            onClose={selection.clear}
          />
        ) : null}
      </div>
      {ready ? (
        <ModelViewerToolbar
          view={view}
          onView={choose}
          look={look}
          onLook={changeLook}
          holes={groups.reduce((sum, group) => sum + group.holes.length, 0)}
          holesOpen={holesOpen}
          onHoles={() => setHolesOpen((open) => !open)}
          edgesOnly={readyScene?.data ? edgesOnly : null}
          onEdgesOnly={() => setEdgesOnly((value) => !value)}
          expanded={expanded}
          onExpand={() => setExpanded((value) => !value)}
          helpId={helpId}
        />
      ) : null}
    </>
  );

  if (!expanded) return <div className={cn("flex flex-col gap-2", className)}>{viewer}</div>;
  return (
    <>
      {/* Guarda o lugar na página, para nada pular enquanto a peça está na tela cheia. */}
      <div className={cn("rounded-xl border border-dashed bg-muted/30", className)} aria-hidden="true" />
      <Dialog.Root
        open
        onOpenChange={(open, details) => {
          // O Esc que limpou a medida (marcado pelo visualizador) não sai da tela cheia; o seguinte sai.
          if (open || isMeasureEscape(details.event)) return;
          if (idle) setExpanded(false);
          else selection.clear();
        }}
      >
        <Dialog.Portal>
          <Dialog.Popup className="fixed inset-0 z-50 flex flex-col gap-2 bg-background p-2 outline-none sm:p-4">
            <Dialog.Title className="sr-only">{`Modelo 3D de ${title}, em tela cheia`}</Dialog.Title>
            {viewer}
          </Dialog.Popup>
        </Dialog.Portal>
      </Dialog.Root>
    </>
  );
}

function canUseWebGL(): boolean {
  try {
    const canvas = document.createElement("canvas");
    return Boolean(canvas.getContext("webgl2") ?? canvas.getContext("webgl"));
  } catch {
    return false;
  }
}

/**
 * As cores da peça saem dos tokens do tema (que estão em oklch), convertidas para algo que o WebGL lê. A
 * superfície fica no meio do caminho entre o texto apagado e o fundo, para as arestas aparecerem por cima
 * nos dois temas; o destaque da seleção é a cor primária.
 */
function themeColors(element: HTMLElement): SceneColors {
  const style = getComputedStyle(element);
  const muted = toRgb(style.getPropertyValue("--muted-foreground"), [154, 160, 170]);
  const background = toRgb(style.getPropertyValue("--background"), [255, 255, 255]);
  const foreground = toRgb(style.getPropertyValue("--foreground"), [31, 36, 48]);
  const primary = toRgb(style.getPropertyValue("--primary"), [79, 70, 229]);
  const surface = muted.map((channel, index) => Math.round(channel * 0.55 + background[index]! * 0.45));
  return { surface: rgb(surface), edges: rgb(foreground), accent: rgb(primary) };
}

type Rgb = [number, number, number];

function toRgb(color: string, fallback: Rgb): Rgb {
  const value = color.trim();
  const context = value ? document.createElement("canvas").getContext("2d") : null;
  if (!context) return fallback;
  context.fillStyle = value;
  context.fillRect(0, 0, 1, 1);
  const [r = 0, g = 0, b = 0] = context.getImageData(0, 0, 1, 1).data;
  return [r, g, b];
}

function rgb([r, g, b]: number[]): string {
  return `rgb(${r}, ${g}, ${b})`;
}
