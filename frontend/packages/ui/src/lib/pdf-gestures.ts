// Os gestos do leitor de PDF sobre a área de rolagem, sem React: cada um liga os seus eventos e devolve como desligar.

/** O que o gesto pede ao documento. */
export type PdfGestureTarget = {
  /** Multiplica o zoom em volta de um ponto da tela. */
  zoomAt: (factor: number, x: number, y: number) => void;
  /** Alterna entre o encaixe e uma aproximação em volta do ponto. */
  toggleZoomAt: (x: number, y: number) => void;
};

type Stop = () => void;

/**
 * Zoom pelo gesto: pinça no toque e Ctrl + roda (ou a pinça do touchpad, que o navegador entrega assim) no
 * computador, sempre em volta do ponto do gesto. O navegador não amplia a página inteira: o gesto é do documento.
 */
export function zoomGestures(host: HTMLElement, target: () => PdfGestureTarget | null): Stop {
  const onWheel = (event: WheelEvent) => {
    if (!event.ctrlKey && !event.metaKey) return;
    event.preventDefault();
    // Roda de mouse anda de 100 em 100; touchpad, de pouco em pouco. A exponencial deixa os dois suaves.
    const factor = Math.exp(-event.deltaY / (event.deltaMode === 1 ? 10 : 300));
    target()?.zoomAt(factor, event.clientX, event.clientY);
  };

  let distance = 0;
  const span = (touches: TouchList) =>
    Math.hypot(touches[0]!.clientX - touches[1]!.clientX, touches[0]!.clientY - touches[1]!.clientY);
  const onTouchStart = (event: TouchEvent) => {
    if (event.touches.length === 2) distance = span(event.touches);
  };
  const onTouchMove = (event: TouchEvent) => {
    if (event.touches.length !== 2 || distance === 0) return;
    event.preventDefault();
    const next = span(event.touches);
    const [a, b] = [event.touches[0]!, event.touches[1]!];
    target()?.zoomAt(next / distance, (a.clientX + b.clientX) / 2, (a.clientY + b.clientY) / 2);
    distance = next;
  };
  const onTouchEnd = (event: TouchEvent) => {
    if (event.touches.length < 2) distance = 0;
  };

  host.addEventListener("wheel", onWheel, { passive: false });
  host.addEventListener("touchstart", onTouchStart, { passive: true });
  host.addEventListener("touchmove", onTouchMove, { passive: false });
  host.addEventListener("touchend", onTouchEnd);
  host.addEventListener("touchcancel", onTouchEnd);
  return () => {
    host.removeEventListener("wheel", onWheel);
    host.removeEventListener("touchstart", onTouchStart);
    host.removeEventListener("touchmove", onTouchMove);
    host.removeEventListener("touchend", onTouchEnd);
    host.removeEventListener("touchcancel", onTouchEnd);
  };
}

/** Onde o arrasto do mouse é de outra coisa: selecionar texto, seguir um link, preencher um campo. */
const NOT_PAN =
  ".textLayer span, .textLayer br, .annotationLayer a, .annotationLayer section, input, textarea, select, button";

/** Quanto o mouse anda antes de o clique virar arrasto. */
const DRAG_START = 4;

/**
 * Arrastar com o mouse move o documento, como num mapa: pelo botão esquerdo fora do texto (em cima do texto, o
 * arrasto seleciona) e sempre pelo botão do meio. Enquanto move, a área leva `data-panning` (o cursor fechado).
 */
export function dragToPan(host: HTMLElement): Stop {
  let drag: { id: number; x: number; y: number; left: number; top: number; active: boolean } | null = null;

  const onDown = (event: PointerEvent) => {
    if (event.pointerType !== "mouse") return;
    const middle = event.button === 1;
    if (event.button !== 0 && !middle) return;
    const element = event.target instanceof Element ? event.target : null;
    if (!middle && element?.closest(NOT_PAN)) return;
    // O clique na barra de rolagem cai na própria área, fora da parte visível do conteúdo.
    if (element === host && (event.offsetX >= host.clientWidth || event.offsetY >= host.clientHeight)) return;
    drag = {
      id: event.pointerId,
      x: event.clientX,
      y: event.clientY,
      left: host.scrollLeft,
      top: host.scrollTop,
      active: false,
    };
  };

  const onMove = (event: PointerEvent) => {
    if (!drag || event.pointerId !== drag.id) return;
    const dx = event.clientX - drag.x;
    const dy = event.clientY - drag.y;
    if (!drag.active) {
      if (Math.hypot(dx, dy) < DRAG_START) return;
      drag.active = true;
      host.dataset.panning = "";
      host.setPointerCapture?.(event.pointerId);
      host.ownerDocument.getSelection()?.removeAllRanges();
    }
    host.scrollLeft = drag.left - dx;
    host.scrollTop = drag.top - dy;
  };

  const onUp = (event: PointerEvent) => {
    if (!drag || event.pointerId !== drag.id) return;
    const moved = drag.active;
    drag = null;
    if (!moved) return;
    delete host.dataset.panning;
    if (host.hasPointerCapture?.(event.pointerId)) host.releasePointerCapture(event.pointerId);
  };

  // O botão do meio, por padrão, liga a rolagem automática do navegador: aqui ele arrasta.
  const onMouseDown = (event: MouseEvent) => {
    if (event.button === 1) event.preventDefault();
  };

  host.addEventListener("pointerdown", onDown);
  host.addEventListener("pointermove", onMove);
  host.addEventListener("pointerup", onUp);
  host.addEventListener("pointercancel", onUp);
  host.addEventListener("mousedown", onMouseDown);
  return () => {
    delete host.dataset.panning;
    host.removeEventListener("pointerdown", onDown);
    host.removeEventListener("pointermove", onMove);
    host.removeEventListener("pointerup", onUp);
    host.removeEventListener("pointercancel", onUp);
    host.removeEventListener("mousedown", onMouseDown);
  };
}

const DOUBLE_TAP_MS = 300;
const DOUBLE_TAP_REACH = 30;
const TAP_SLOP = 10;
const NO_TAP = { time: 0, x: 0, y: 0 };

/** Dois toques seguidos no mesmo lugar aproximam ali; de novo, voltam ao encaixe. Como nas fotos do celular. */
export function doubleTap(host: HTMLElement, target: () => PdfGestureTarget | null): Stop {
  let start: { x: number; y: number } | null = null;
  let last = NO_TAP;

  const onStart = (event: TouchEvent) => {
    const touch = event.touches[0];
    if (event.touches.length !== 1 || !touch) {
      start = null;
      last = NO_TAP;
      return;
    }
    start = { x: touch.clientX, y: touch.clientY };
  };

  const onEnd = (event: TouchEvent) => {
    const touch = event.changedTouches[0];
    const from = start;
    start = null;
    if (!from || !touch || event.touches.length > 0) return;
    if (Math.hypot(touch.clientX - from.x, touch.clientY - from.y) > TAP_SLOP) return;
    if (event.target instanceof Element && event.target.closest("a, input, textarea, select, button")) return;
    const near = Math.hypot(touch.clientX - last.x, touch.clientY - last.y) < DOUBLE_TAP_REACH;
    if (event.timeStamp - last.time < DOUBLE_TAP_MS && near) {
      // Sem o clique (e o zoom do navegador) que viriam depois do segundo toque.
      event.preventDefault();
      last = NO_TAP;
      target()?.toggleZoomAt(touch.clientX, touch.clientY);
      return;
    }
    last = { time: event.timeStamp, x: touch.clientX, y: touch.clientY };
  };

  host.addEventListener("touchstart", onStart, { passive: true });
  host.addEventListener("touchend", onEnd, { passive: false });
  return () => {
    host.removeEventListener("touchstart", onStart);
    host.removeEventListener("touchend", onEnd);
  };
}
