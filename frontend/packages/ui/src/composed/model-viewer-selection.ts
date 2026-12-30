import { useCallback, useEffect, useMemo, useRef, useState, type PointerEvent } from "react";
import { markMeasureEscape } from "@foundation/ui/lib/model-escape";
import type { ModelPick, Readout } from "@foundation/ui/lib/model-measure";
import type { ModelScene } from "@foundation/ui/composed/model-viewer-scene";

// Um clique é um toque sem arrastar: acima disto (em pixels) foi giro da câmera.
const CLICK_SLOP = 5;

type Picked = { scene: ModelScene | null; picks: ModelPick[]; awaiting: boolean };

/** O que está sob o mouse, já lido, e onde (pixels dentro do visualizador): a consulta sem clicar. */
export type HoverTag = { title: string; value: string; x: number; y: number };

/**
 * A seleção do visualizador: o destaque sob o mouse (direto na cena, sem passar pelo React), os elementos
 * escolhidos, a leitura deles e onde cada ponto aparece na tela (refeito quando a câmera mexe).
 *
 * Clique escolhe um elemento; Shift + clique, ou o botão "Medir até outro" e um clique, junta o segundo;
 * clique no vazio ou Esc limpa. A seleção pertence à cena: trocar de modelo começa do zero.
 */
export function useModelSelection(scene: ModelScene | null, { edges = false }: { edges?: boolean } = {}) {
  const [state, setState] = useState<Picked>({ scene: null, picks: [], awaiting: false });
  const [hover, setHover] = useState<HoverTag | null>(null);
  const [, setFrame] = useState(0);
  const down = useRef<{ x: number; y: number } | null>(null);
  const hoverKey = useRef("");
  const hoverFrame = useRef(0);

  const current = state.scene === scene ? state : { scene, picks: [], awaiting: false };
  const { picks, awaiting } = current;

  const clear = useCallback(() => setState({ scene, picks: [], awaiting: false }), [scene]);

  useEffect(() => {
    scene?.setSelection(picks);
  }, [picks, scene]);

  // Os rótulos acompanham a câmera; só escuta enquanto há algo selecionado.
  useEffect(() => {
    if (!scene || picks.length === 0) return;
    let pending = 0;
    const off = scene.onCameraChange(() => {
      cancelAnimationFrame(pending);
      pending = requestAnimationFrame(() => setFrame((value) => value + 1));
    });
    return () => {
      cancelAnimationFrame(pending);
      off();
    };
  }, [picks, scene]);

  useEffect(() => {
    if (picks.length === 0 && !awaiting) return;
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== "Escape") return;
      markMeasureEscape(event);
      clear();
    };
    // Na captura: o Esc chega aqui antes da janela (Base UI) em volta do visualizador, que o segura para si e o
    // impediria de limpar a medida. A marca no evento diz à janela que este Esc já foi usado.
    window.addEventListener("keydown", onKey, true);
    return () => window.removeEventListener("keydown", onKey, true);
  }, [picks, awaiting, clear]);

  const readout: Readout | null = useMemo(() => {
    if (!scene || picks.length === 0) return null;
    return picks.length > 1 ? scene.measure(picks[0]!, picks[1]!) : scene.describe(picks[0]!);
  }, [picks, scene]);

  const onPointerDown = (event: PointerEvent) => {
    down.current = event.target instanceof HTMLCanvasElement ? { x: event.clientX, y: event.clientY } : null;
    // Ao girar a peça, a leitura do mouse sai de cena (ela volta no próximo movimento).
    cancelAnimationFrame(hoverFrame.current);
    hoverKey.current = "";
    scene?.setHover(null);
    setHover(null);
  };

  const onPointerUp = (event: PointerEvent) => {
    const start = down.current;
    down.current = null;
    if (!start || event.button !== 0 || !scene) return;
    if (Math.hypot(event.clientX - start.x, event.clientY - start.y) > CLICK_SLOP) return;
    const hit = scene.pick(event.clientX, event.clientY, { touch: event.pointerType !== "mouse", edges });
    const first = picks[0];
    if (!hit) setState({ scene, picks: [], awaiting: false });
    else if (first && (awaiting || event.shiftKey)) {
      // O mesmo elemento de novo não é medida (daria zero): segue esperando o segundo.
      if (hit.kind !== "surface" && pickKey(hit) === pickKey(first))
        setState({ scene, picks: [first], awaiting: true });
      else setState({ scene, picks: [first, hit], awaiting: false });
    } else setState({ scene, picks: [hit], awaiting: false });
  };

  const onPointerMove = (event: PointerEvent) => {
    if (event.pointerType !== "mouse" || event.buttons !== 0 || !scene) return;
    const { clientX, clientY } = event;
    const box = event.currentTarget.getBoundingClientRect();
    cancelAnimationFrame(hoverFrame.current);
    hoverFrame.current = requestAnimationFrame(() => {
      const hit = scene.pick(clientX, clientY, { edges });
      const key = hit ? pickKey(hit) : "";
      if (key === hoverKey.current) return;
      hoverKey.current = key;
      scene.setHover(hit);
      // A leitura vai junto do cursor, menos o "ponto" de um modelo sem mapa, que não diz nada.
      const read = hit && hit.kind !== "surface" ? scene.describe(hit) : null;
      setHover(
        hit
          ? {
              title: read?.title ?? "",
              value: read?.value ?? "",
              x: clientX - box.left,
              y: clientY - box.top,
            }
          : null,
      );
    });
  };

  const onPointerLeave = () => {
    cancelAnimationFrame(hoverFrame.current);
    hoverKey.current = "";
    scene?.setHover(null);
    setHover(null);
  };

  const last = picks.at(-1);
  const from = readout?.from && scene ? scene.project(readout.from) : null;
  const to = readout?.to && scene ? scene.project(readout.to) : null;
  const pointed = last && scene && picks.length === 1 ? scene.project(last.point) : null;

  return {
    readout,
    awaiting,
    hovering: Boolean(hover),
    hover: hover?.value ? hover : null,
    count: picks.length,
    from,
    to,
    marker: pointed,
    clear,
    startMeasure: () => setState({ scene, picks, awaiting: true }),
    /** Escolhe um elemento sem clique (a lista de furos), como um clique simples na peça. */
    select: (pick: ModelPick) => setState({ scene, picks: [pick], awaiting: false }),
    /** O furo escolhido sozinho, para a lista de furos marcar o grupo dele. */
    selectedHole: picks.length === 1 && picks[0]!.kind === "hole" ? picks[0]!.hole : null,
    handlers: { onPointerDown, onPointerUp, onPointerMove, onPointerLeave },
  };
}

function pickKey(pick: ModelPick): string {
  switch (pick.kind) {
    case "face":
      return `f${pick.face}`;
    case "hole":
      return `h${pick.hole}`;
    case "edge":
      return `e${pick.edge}`;
    case "vertex":
      return `v${pick.point.join(",")}`;
    case "surface":
      return "s";
  }
}
