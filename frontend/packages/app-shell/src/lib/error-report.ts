// Quem recebe um erro que a pessoa quis reportar. O aviso de erro (`notify.ts`) está em toda tela, até no
// login; o botão Reportar, só na área logada e só quando o app o liga. Este registro fica no meio: o botão
// se inscreve quando existe, e o aviso oferece "Reportar" só se houver alguém inscrito. Assim o aviso não
// carrega o código do botão para as telas que não o têm.

export type ReportableError = { message: string; code?: string; traceId?: string };

type ErrorReporter = (error: ReportableError) => void;

let reporter: ErrorReporter | null = null;

/** O botão Reportar se inscreve ao ficar disponível e sai (`null`) ao deixar de estar. */
export function setErrorReporter(next: ErrorReporter | null): void {
  reporter = next;
}

/** Quem recebe o erro, se houver: sem ninguém, o aviso segue como era. */
export function getErrorReporter(): ErrorReporter | null {
  return reporter;
}
