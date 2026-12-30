// Colunas presas à esquerda numa tabela que rola para o lado. Em tela estreita (`@container/page`
// abaixo de 42rem) a seleção e o nome da linha ficam parados enquanto as outras colunas passam por
// baixo; sem isso, quem rola até "Valor" não sabe mais de que linha é cada número. No monitor a
// tabela cabe e nada fica preso.
//
// As classes estão escritas por inteiro para o Tailwind encontrá-las.

/** A célula presa precisa de fundo próprio (as outras passam por baixo); a selecionada acompanha a linha. */
const CELL =
  "@max-2xl/page:sticky @max-2xl/page:z-10 @max-2xl/page:bg-background @max-2xl/page:in-data-[state=selected]:bg-muted";

/** O cabeçalho tem o tom do `TableHeader` (muted a 40%), mas opaco. */
const HEAD =
  "@max-2xl/page:sticky @max-2xl/page:z-10 @max-2xl/page:bg-[color-mix(in_oklab,var(--color-muted)_40%,var(--color-background))]";

/** A coluna da caixa de seleção, a primeira. A largura é fixa: o nome se prende logo depois dela. */
const CHECK = "@max-2xl/page:left-0 @max-2xl/page:w-10 @max-2xl/page:min-w-10";
export const pinnedCheck = { head: `${HEAD} ${CHECK}`, cell: `${CELL} ${CHECK}` };

/** A coluna do nome: logo depois da seleção, quando ela existe; um fio marca onde a rolagem passa. */
export function pinnedName(afterCheck: boolean) {
  const left = afterCheck ? "@max-2xl/page:left-10" : "@max-2xl/page:left-0";
  const edge = "@max-2xl/page:shadow-[inset_-1px_0_0_var(--color-border)]";
  return { head: `${HEAD} ${left} ${edge}`, cell: `${CELL} ${left} ${edge}` };
}
