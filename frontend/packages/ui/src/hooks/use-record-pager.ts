import { useState } from "react";

export type RecordPager = {
  /** Vai ao anterior da lista; sem ele, o registro aberto é o primeiro. */
  onPrevious?: () => void;
  /** Vai ao próximo da lista; sem ele, o registro aberto é o último. */
  onNext?: () => void;
  /** Onde o registro está, a partir de 1; sem posição quando ele não está (ou não está mais) na lista. */
  position?: { current: number; total: number };
};

/**
 * O anterior e o próximo de um registro aberto por cima da lista (`pager` do `RecordDialog`). `ids` é a
 * lista na ordem em que a pessoa a vê, com o filtro e a página dela. Registro que saiu da lista enquanto
 * estava aberto (mudou de situação e o filtro o tirou) guarda o lugar: o próximo é quem ficou no lugar
 * dele. Registro que nunca esteve na lista (aberto pelo link) fica sem anterior nem próximo.
 */
export function useRecordPager(
  ids: readonly string[],
  openId: string | undefined,
  onOpen: (id: string) => void,
): RecordPager | undefined {
  const found = openId === undefined ? -1 : ids.indexOf(openId);
  const [last, setLast] = useState<{ id: string; index: number }>();
  if (openId !== undefined && found >= 0 && (last?.id !== openId || last.index !== found)) {
    setLast({ id: openId, index: found });
  }
  // Fechou: o lugar guardado era daquela abertura.
  if (openId === undefined && last) setLast(undefined);

  const inList = found >= 0;
  if (openId === undefined || (!inList && last?.id !== openId)) return undefined;

  const index = inList ? found : (last?.index ?? 0);
  const previous = ids[index - 1];
  const next = ids[inList ? index + 1 : index];
  if (!inList && previous === undefined && next === undefined) return undefined;

  return {
    onPrevious: previous === undefined ? undefined : () => onOpen(previous),
    onNext: next === undefined ? undefined : () => onOpen(next),
    position: inList ? { current: index + 1, total: ids.length } : undefined,
  };
}

/**
 * O anterior e o próximo de um registro aberto por cima de um quadro: anda pela coluna em que ele estava ao
 * abrir. Quem tria a coluna "Novo" e move o cartão aberto segue para o próximo de "Novo", e não para a
 * coluna aonde o cartão foi.
 */
export function useBoardPager(
  columns: readonly { id: string; ids: readonly string[] }[],
  openId: string | undefined,
  onOpen: (id: string) => void,
): RecordPager | undefined {
  const [home, setHome] = useState<{ id: string; columnId: string }>();
  if (openId === undefined) {
    if (home) setHome(undefined);
  } else if (home?.id !== openId) {
    const column = columns.find((candidate) => candidate.ids.includes(openId));
    if (column) setHome({ id: openId, columnId: column.id });
  }
  const column =
    home?.id === openId ? columns.find((candidate) => candidate.id === home?.columnId) : undefined;
  return useRecordPager(column?.ids ?? [], openId, onOpen);
}
