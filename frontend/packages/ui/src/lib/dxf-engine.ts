// O motor do visualizador de DXF: o `dxf-viewer` (WebGL, sobre o three.js que o visualizador 3D já usa), carregado só
// quando um DXF é aberto, para a tela que tem o botão não pagar pela biblioteca. Lê o arquivo na própria página, sem
// worker (o CSP continua `'self'`) e sem fontes: as linhas, arcos, polilinhas, splines e hachuras aparecem; o texto
// do desenho não, o que basta para o DXF de corte, que é contorno.

async function load() {
  const [{ DxfViewer }, { Color }] = await Promise.all([import("dxf-viewer"), import("three")]);
  return { DxfViewer, Color };
}

export type DxfEngine = Awaited<ReturnType<typeof load>>;

let engine: Promise<DxfEngine> | null = null;

/** A biblioteca, baixada uma vez por sessão. Se o download falhar, a próxima abertura tenta de novo. */
export function loadDxfEngine(): Promise<DxfEngine> {
  engine ??= load().catch((error: unknown) => {
    engine = null;
    throw error;
  });
  return engine;
}

/** Adianta o download da biblioteca (ao passar o mouse no botão que abre o DXF). Falha aqui não é erro. */
export const preloadDxfEngine = () => void loadDxfEngine().catch(() => undefined);

/** As unidades do cabeçalho do DXF (`$INSUNITS`) que a tela mostra; as outras ficam sem unidade. */
const UNITS: Record<number, string> = { 1: "pol", 2: "pés", 4: "mm", 5: "cm", 6: "m" };

/** O tamanho do desenho, "245 × 120,5 mm", a partir dos limites e das unidades do cabeçalho. */
export function dxfSize(
  bounds: { minX: number; maxX: number; minY: number; maxY: number } | null,
  insUnits: unknown,
): string | null {
  if (!bounds) return null;
  const format = (value: number) => value.toLocaleString("pt-BR", { maximumFractionDigits: 1 });
  const unit = typeof insUnits === "number" ? UNITS[insUnits] : undefined;
  const size = `${format(bounds.maxX - bounds.minX)} × ${format(bounds.maxY - bounds.minY)}`;
  return unit ? `${size} ${unit}` : size;
}
