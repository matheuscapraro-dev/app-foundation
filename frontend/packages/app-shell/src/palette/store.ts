// Se a paleta de comandos está aberta: abre pelo atalho, pelo botão de busca do cabeçalho ou por
// qualquer tela, sem passar "abrir" por props.
import type { ComponentType } from "react";
import { createSmallStore, useStoreValue } from "@foundation/app-shell/lib/store";

const palette = createSmallStore({ open: false });

export function setPaletteOpen(open: boolean): void {
  palette.set((current) => (current.open === open ? current : { open }));
}

export function togglePalette(): void {
  palette.set((current) => ({ open: !current.open }));
}

export const usePaletteOpen = () => useStoreValue(palette, (state) => state.open);

// Os itens que chegam depois (do servidor) não entram na contagem da biblioteca da paleta, que só reconta
// quando o texto muda: a seção que busca no servidor diz aqui quantos mostra, e o "Nada encontrado" respeita.
const lateResults = createSmallStore<{ counts: Record<string, number> }>({ counts: {} });

/** Quantos itens a seção `id` mostra que vieram depois do texto digitado (do servidor, ou o "Buscando…"). */
export function setPaletteLateResults(id: string, count: number): void {
  lateResults.set((current) =>
    (current.counts[id] ?? 0) === count ? current : { counts: { ...current.counts, [id]: count } },
  );
}

export const usePaletteHasLateResults = () =>
  useStoreValue(lateResults, (state) => Object.values(state.counts).some((count) => count > 0));

/** Uma seção da paleta: desenha um `<CommandGroup>`. `search` é o que a pessoa digitou. */
export type PaletteSectionComponent = ComponentType<{ close: () => void; search: string }>;

/** As seções, na ordem em que aparecem. Ação global nova do app entra numa seção dele. */
export type PaletteSection = { id: string; Section: PaletteSectionComponent };

/** Baixa o diálogo; chamado ao abrir e quando o ponteiro chega no botão de busca. */
export const loadPaletteDialog = () => import("@foundation/app-shell/palette/palette-dialog");
