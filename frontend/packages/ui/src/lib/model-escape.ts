// O Esc que limpou uma medida no visualizador. O visualizador escuta o Esc na captura (antes da janela em volta,
// que o segura para si) e marca o evento; a janela, ao receber o mesmo Esc, vê a marca e não fecha. A marca vai no
// próprio evento, e não no estado da tela: quando a janela pergunta, a tela pode já ter se atualizado ou não.
const measureEscapes = new WeakSet<Event>();

/** Marca o Esc que limpou uma medida. */
export function markMeasureEscape(event: Event): void {
  measureEscapes.add(event);
}

/** Este Esc já foi usado para limpar uma medida (e não deve fechar nada). */
export function isMeasureEscape(event: Event | undefined): boolean {
  return event !== undefined && measureEscapes.has(event);
}
