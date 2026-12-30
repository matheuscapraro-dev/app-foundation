// Como o que abre por cima entra e sai. São transições (não keyframes) sobre os atributos que o
// Base UI põe no popup: `data-starting-style` é o estado de onde ele vem ao abrir e
// `data-ending-style`, para onde vai ao fechar. Fechar no meio da abertura volta de onde está.
// Durações e curvas vêm dos tokens; a curva é a padrão do Tailwind, redefinida em globals.css.

/**
 * Para um `<ViewTransition>` do React em volta de um item de lista (cartão, linha, nota): o item
 * novo entra subindo, o que sai some, e o que muda de lugar desliza até lá (o padrão do navegador).
 * Só anima mudanças feitas numa transição do React: passe a lista por `useDeferredValue` (memoizada,
 * senão a transição nunca termina). As classes estão em globals.css.
 */
export const listItemMotion = { enter: "vt-enter", exit: "vt-exit" } as const;

/** O fundo escurecido atrás de um diálogo: só aparece e some, mais depressa ao sair. */
export const overlayMotion =
  "transition-opacity duration-(--duration-normal) data-starting-style:opacity-0 data-ending-style:opacity-0 data-ending-style:duration-(--duration-fast)";

/** Uma janela no centro da tela: surge crescendo um pouco e sai encolhendo um pouco menos. */
export const dialogMotion =
  "transition-[opacity,scale] duration-(--duration-normal) data-starting-style:scale-[0.96] data-starting-style:opacity-0 data-ending-style:scale-[0.98] data-ending-style:opacity-0 data-ending-style:duration-(--duration-fast)";

/**
 * Um popup preso a um gatilho (menu, seletor, popover, dica): cresce a partir do ponto de onde
 * saiu (`--transform-origin`, do Base UI) e chega deslizando 4px do lado do gatilho.
 */
export const popupMotion =
  "origin-(--transform-origin) transition-[opacity,scale,translate] duration-(--duration-fast) data-starting-style:scale-[0.96] data-starting-style:opacity-0 data-ending-style:scale-[0.96] data-ending-style:opacity-0 data-[side=bottom]:data-starting-style:-translate-y-1 data-[side=top]:data-starting-style:translate-y-1 data-[side=left]:data-starting-style:translate-x-1 data-[side=inline-start]:data-starting-style:translate-x-1 data-[side=right]:data-starting-style:-translate-x-1 data-[side=inline-end]:data-starting-style:-translate-x-1";
