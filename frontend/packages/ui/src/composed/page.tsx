import type { ComponentProps, ReactNode } from "react";
import { cn } from "@foundation/ui/lib/utils";

/**
 * Moldura padrão de uma tela: largura máxima, respiros e um contêiner para container queries
 * (`@container/page`). O layout de dentro reage ao espaço que a tela tem, não ao tamanho do
 * aparelho: com um painel aberto ao lado, a mesma tela se reorganiza sozinha. A largura máxima é
 * larga (quase um monitor Full HD sem a barra lateral): listas e quadros usam o espaço em vez de
 * deixar faixas vazias dos lados. Tela de formulário estreita a moldura e se organiza em colunas.
 */
export function Page({ className, ...props }: ComponentProps<"div">) {
  return (
    <div
      data-slot="page"
      className={cn(
        // Surge em vez de pular quando substitui a tela de carregando; na troca de rota, quem anima é
        // a transição de tela (globals.css desliga este fade enquanto ela roda).
        "@container/page mx-auto flex w-full max-w-[100rem] flex-1 flex-col gap-6 p-4 transition-opacity duration-(--duration-normal) md:p-6 starting:opacity-0",
        // Com a barra das ações em lote à vista, a última linha ainda rola para cima dela.
        "in-[body:has([data-slot=selection-bar])]:pb-24",
        className,
      )}
      {...props}
    />
  );
}

export function PageHeader({
  title,
  description,
  actions,
}: {
  title: string;
  description?: ReactNode;
  actions?: ReactNode;
}) {
  return (
    <div className="flex flex-wrap items-start justify-between gap-x-3 gap-y-3">
      {/* O bloco do título pede ao menos 12rem e cresce; a descrição quebra de linha dentro dele.
          Assim, no celular, uma ação curta ("Novo negócio") fica ao lado do título em vez de descer. */}
      <div className="min-w-0 flex-[1_1_12rem] space-y-1">
        {/* Em tela estreita o título quebra em até duas linhas em vez de ser cortado (o nome de uma
            conta ou empresa é a parte útil). */}
        <h1 className="truncate font-heading text-2xl font-semibold tracking-tight @max-2xl/page:line-clamp-2 @max-2xl/page:break-words @max-2xl/page:whitespace-normal">
          {title}
        </h1>
        {description ? <p className="text-sm text-muted-foreground">{description}</p> : null}
      </div>
      {/* Em tela estreita as ações quebram de linha em vez de sair pela borda. */}
      {actions ? <div className="flex max-w-full flex-wrap items-center gap-2">{actions}</div> : null}
    </div>
  );
}
