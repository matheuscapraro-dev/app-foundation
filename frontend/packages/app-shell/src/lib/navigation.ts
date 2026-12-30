/**
 * Sai do app para outro endereço (o provedor de identidade, por exemplo), com navegação completa
 * do navegador. Um lugar só, para as provas conseguirem observar sem sair de verdade.
 */
export function leaveApp(url: string): void {
  window.location.assign(url);
}

/** Recarrega a página inteira (versão nova do app). Também aqui, para as provas observarem. */
export function reloadApp(): void {
  window.location.reload();
}
