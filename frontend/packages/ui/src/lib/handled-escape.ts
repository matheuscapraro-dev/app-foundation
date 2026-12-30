// O Esc que já foi usado dentro de uma janela (fechar a busca do leitor de PDF, por exemplo). Quem usou marca o
// evento na captura; a janela em volta, ao receber o mesmo Esc, vê a marca e não fecha. A marca vai no próprio
// evento, e não no estado da tela, pelo mesmo motivo do `model-escape`.
const handled = new WeakSet<Event>();

/** Marca o Esc que já fez alguma coisa. */
export function markHandledEscape(event: Event): void {
  handled.add(event);
}

/** Este Esc já foi usado (e não deve fechar a janela). */
export function isHandledEscape(event: Event | undefined): boolean {
  return event !== undefined && handled.has(event);
}
