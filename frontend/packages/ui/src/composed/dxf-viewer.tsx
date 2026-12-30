import { Dialog as DialogPrimitive } from "@base-ui/react/dialog";
import { DownloadIcon, ScanIcon, XIcon } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { Button, buttonVariants } from "@foundation/ui/components/button";
import { Spinner } from "@foundation/ui/components/spinner";
import { Hint } from "@foundation/ui/composed/hint";
import { dxfSize, loadDxfEngine } from "@foundation/ui/lib/dxf-engine";
import { dialogMotion, overlayMotion } from "@foundation/ui/lib/motion";
import { cn } from "@foundation/ui/lib/utils";

export type ViewerDxf = {
  /** Chave estável (o id do arquivo). */
  id: string;
  name: string;
  /** O endereço que entrega o DXF (pode redirecionar para o storage). */
  src: string;
  /** O endereço que baixa com o nome original. */
  downloadHref?: string;
};

type DxfViewerProps = {
  file: ViewerDxf | null;
  open: boolean;
  onOpenChange: (open: boolean) => void;
};

/**
 * O DXF (o desenho de corte, a planificação) numa janela que ocupa a tela, desenhado em 2D: arrastar move, a roda
 * ou a pinça aproximam, "Ajustar" volta ao desenho inteiro, e o canto mostra o tamanho total (largura × altura, na
 * unidade do arquivo). Se não abrir, oferece tentar de novo e baixar. Esc fecha.
 *
 * É pesado: no app, carregue sob demanda (`lazyOverlay`). O fundo do desenho é sempre escuro, nos dois temas, como
 * nos programas de CAD: as cores das camadas (amarelo, ciano) foram escolhidas para ele.
 */
export function DxfViewer({ file, open: wanted, onOpenChange }: DxfViewerProps) {
  const open = wanted && file !== null;
  const [attempt, setAttempt] = useState(0);

  return (
    <DialogPrimitive.Root open={open} onOpenChange={(next) => onOpenChange(next)}>
      <DialogPrimitive.Portal>
        <DialogPrimitive.Backdrop className={cn("fixed inset-0 z-50 bg-black/60", overlayMotion)} />
        <DialogPrimitive.Popup
          className={cn(
            "fixed inset-0 z-50 flex flex-col overflow-hidden bg-background shadow-xl outline-none sm:inset-3 sm:rounded-xl sm:ring-1 sm:ring-foreground/10 lg:inset-5",
            dialogMotion,
          )}
        >
          {file ? (
            <>
              <header className="flex items-center gap-2 border-b p-2 pt-[max(0.5rem,env(safe-area-inset-top))] sm:px-3">
                <Hint label={file.name}>
                  <DialogPrimitive.Title className="min-w-0 flex-1 truncate text-sm font-medium sm:text-base">
                    {file.name}
                  </DialogPrimitive.Title>
                </Hint>
                {file.downloadHref ? (
                  <Hint label="Baixar">
                    <a
                      href={file.downloadHref}
                      aria-label={`Baixar ${file.name}`}
                      className={buttonVariants({ variant: "ghost", size: "icon" })}
                    >
                      <DownloadIcon />
                    </a>
                  </Hint>
                ) : null}
                <DialogPrimitive.Close render={<Button variant="ghost" size="icon" />}>
                  <XIcon />
                  <span className="sr-only">Fechar</span>
                </DialogPrimitive.Close>
              </header>
              <DxfCanvas key={`${file.id}:${attempt}`} file={file} onRetry={() => setAttempt((n) => n + 1)} />
            </>
          ) : null}
        </DialogPrimitive.Popup>
      </DialogPrimitive.Portal>
    </DialogPrimitive.Root>
  );
}

/** O fundo do desenho (o de CAD), fora dos tokens de propósito: ver o comentário do `DxfViewer`. */
const CANVAS_COLOR = 0x18181b;

type Status =
  { kind: "loading"; progress: number | null } | { kind: "ready"; size: string | null } | { kind: "failed" };

type Viewer = InstanceType<Awaited<ReturnType<typeof loadDxfEngine>>["DxfViewer"]>;

function DxfCanvas({ file, onRetry }: { file: ViewerDxf; onRetry: () => void }) {
  const host = useRef<HTMLDivElement | null>(null);
  const viewer = useRef<Viewer | null>(null);
  const [status, setStatus] = useState<Status>({ kind: "loading", progress: null });

  useEffect(() => {
    let cancelled = false;
    let instance: Viewer | null = null;
    loadDxfEngine()
      .then(async ({ DxfViewer: Engine, Color }) => {
        if (cancelled || !host.current) return;
        instance = new Engine(host.current, {
          autoResize: true,
          antialias: true,
          clearColor: new Color(CANVAS_COLOR),
          colorCorrection: true,
          retainParsedDxf: true,
        });
        viewer.current = instance;
        await instance.Load({
          url: file.src,
          progressCbk: (phase, done, total) => {
            if (!cancelled)
              setStatus({ kind: "loading", progress: phase === "fetch" && total > 0 ? done / total : null });
          },
        });
        if (cancelled) return;
        const bounds = instance.GetBounds();
        if (!bounds) throw new Error("DXF sem desenho");
        const header = (instance.GetDxf() as { header?: Record<string, unknown> } | null)?.header;
        setStatus({ kind: "ready", size: dxfSize(bounds, header?.$INSUNITS) });
      })
      .catch(() => {
        if (!cancelled) setStatus({ kind: "failed" });
      });
    return () => {
      cancelled = true;
      instance?.Destroy();
      viewer.current = null;
    };
  }, [file.src]);

  const fit = () => {
    const current = viewer.current;
    const bounds = current?.GetBounds();
    if (!current || !bounds) return;
    const origin = current.GetOrigin();
    current.FitView(
      bounds.minX - origin.x,
      bounds.maxX - origin.x,
      bounds.minY - origin.y,
      bounds.maxY - origin.y,
    );
  };

  return (
    <div className="relative min-h-0 flex-1 bg-black pb-[env(safe-area-inset-bottom)]">
      {/* O three.js põe o canvas aqui dentro; arrastar e a roda são dele. */}
      <div
        ref={host}
        role="img"
        aria-label={`Desenho de ${file.name}`}
        className={cn("absolute inset-0 touch-none", status.kind === "failed" && "invisible")}
      />
      {status.kind === "loading" ? (
        <p
          role="status"
          className="absolute inset-0 flex flex-col items-center justify-center gap-2 text-sm text-white/70"
        >
          <Spinner className="size-6" aria-hidden="true" />
          {status.progress === null
            ? "Abrindo o desenho…"
            : `Baixando o desenho (${Math.round(status.progress * 100)}%)`}
        </p>
      ) : null}
      {status.kind === "failed" ? (
        <div
          role="alert"
          className="absolute inset-0 flex flex-col items-center justify-center gap-3 p-6 text-center text-white"
        >
          <p className="font-medium">O DXF não abriu</p>
          <p className="max-w-sm text-sm text-white/70">
            O arquivo pode estar corrompido, ser de uma versão que o visualizador não lê ou o navegador estar
            sem aceleração gráfica. Tente de novo ou baixe para abrir no seu programa de CAD.
          </p>
          <div className="flex flex-wrap justify-center gap-2">
            <Button variant="secondary" onClick={onRetry}>
              Tentar de novo
            </Button>
            {file.downloadHref ? (
              <a href={file.downloadHref} className={buttonVariants({ variant: "outline" })}>
                <DownloadIcon data-icon="inline-start" aria-hidden />
                Baixar
              </a>
            ) : null}
          </div>
        </div>
      ) : null}
      {status.kind === "ready" ? (
        <div className="pointer-events-none absolute inset-x-2 bottom-2 flex flex-wrap items-end justify-between gap-2 pb-[env(safe-area-inset-bottom)]">
          <p className="rounded-md bg-black/60 px-2 py-1 text-xs text-white/80">
            {status.size ? <span className="tabular-nums">Tamanho total: {status.size} · </span> : null}
            <span className="pointer-coarse:hidden">Arraste para mover, role para aproximar</span>
            <span className="hidden pointer-coarse:inline">Arraste para mover, pinça para aproximar</span>
          </p>
          <Button
            variant="secondary"
            size="sm"
            className="pointer-events-auto pointer-coarse:h-10"
            onClick={fit}
          >
            <ScanIcon data-icon="inline-start" aria-hidden />
            Ajustar
          </Button>
        </div>
      ) : null}
    </div>
  );
}
