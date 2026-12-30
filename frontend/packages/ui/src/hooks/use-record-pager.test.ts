import { act, renderHook } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { useBoardPager, useRecordPager } from "./use-record-pager";

type Board = { fresh: string[]; doing: string[]; openId: string | undefined };

function board(initial: Board) {
  const onOpen = vi.fn();
  const hook = renderHook(
    ({ fresh, doing, openId }: Board) =>
      useBoardPager(
        [
          { id: "fresh", ids: fresh },
          { id: "doing", ids: doing },
        ],
        openId,
        onOpen,
      ),
    { initialProps: initial },
  );
  return { ...hook, onOpen };
}

describe("anterior e próximo num quadro", () => {
  it("anda só pela coluna do cartão", () => {
    const { result } = board({ fresh: ["a", "b"], doing: ["c"], openId: "b" });

    expect(result.current?.position).toEqual({ current: 2, total: 2 });
    expect(result.current?.onNext).toBeUndefined();
  });

  it("o cartão movido com a janela aberta segue para o próximo da coluna de onde saiu", () => {
    const { result, rerender, onOpen } = board({ fresh: ["a", "b", "c"], doing: ["d"], openId: "b" });

    rerender({ fresh: ["a", "c"], doing: ["b", "d"], openId: "b" });
    act(() => result.current?.onNext?.());

    expect(onOpen).toHaveBeenCalledExactlyOnceWith("c");
  });

  it("fechado e aberto de novo, vale a coluna em que está agora", () => {
    const { result, rerender } = board({ fresh: ["a", "b"], doing: ["d"], openId: "b" });
    const moved = { fresh: ["a"], doing: ["b", "d"] };
    rerender({ ...moved, openId: "b" });
    rerender({ ...moved, openId: undefined });

    rerender({ ...moved, openId: "b" });

    expect(result.current?.position).toEqual({ current: 1, total: 2 });
  });
});

it("fechado depois de sair da lista, reabrir pelo link não traz os vizinhos de antes", () => {
  const { result, rerender } = renderHook(
    ({ ids, openId }: { ids: string[]; openId: string | undefined }) => useRecordPager(ids, openId, vi.fn()),
    { initialProps: { ids: ["a", "b", "c"], openId: "b" as string | undefined } },
  );
  rerender({ ids: ["a", "c"], openId: "b" });
  expect(result.current?.onNext).toBeDefined();
  rerender({ ids: ["a", "c"], openId: undefined });

  rerender({ ids: ["a", "c"], openId: "b" });

  expect(result.current).toBeUndefined();
});
