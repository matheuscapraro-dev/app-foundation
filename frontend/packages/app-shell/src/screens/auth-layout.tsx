// As telas públicas de todo app do ecossistema ficam em `screens/` (entrar, criar conta, concluir o
// cadastro, sem acesso e o link do convite), uma por arquivo para cada rota baixar só a sua. O app
// monta as rotas (`/login`, `/register`, `/signup/finish`, `/no-access`, `/invite`), esta moldura com
// a marca dele e passa a busca de cada endereço.
import type { ReactNode } from "react";

/** Moldura das telas públicas: a marca do app no topo e o cartão no centro. */
export function AuthLayout({ logo, children }: { logo: ReactNode; children: ReactNode }) {
  return (
    <main className="flex min-h-dvh flex-1 flex-col items-center justify-center gap-6 p-4 sm:p-6">
      {logo}
      <div className="w-full max-w-sm">{children}</div>
    </main>
  );
}
