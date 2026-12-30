import { beforeEach, describe, expect, it } from "vitest";
import { draftAge, readDraft, sweepDrafts, writeDraft } from "./form-draft";

const text = (raw: unknown) => (typeof raw === "string" ? raw : null);
const DAY = 24 * 60 * 60 * 1000;

describe("rascunho de formulário", () => {
  beforeEach(() => localStorage.clear());

  it("devolve o que foi guardado, com a hora", () => {
    writeDraft("ordem.ana", "Chapa 3 mm", 1_000);

    expect(readDraft("ordem.ana", text, 2_000)).toEqual({ value: "Chapa 3 mm", savedAt: new Date(1_000) });
  });

  it("sem nada guardado, não há rascunho", () => {
    expect(readDraft("ordem.ana", text)).toBeNull();
  });

  it("gravar null apaga", () => {
    writeDraft("ordem.ana", "Chapa 3 mm");
    writeDraft("ordem.ana", null);

    expect(readDraft("ordem.ana", text)).toBeNull();
  });

  it("o que a tela não entende mais é apagado", () => {
    writeDraft("ordem.ana", { formato: "antigo" });

    expect(readDraft("ordem.ana", text)).toBeNull();
    expect(localStorage.length).toBe(0);
  });

  it("depois de sete dias o rascunho vence", () => {
    writeDraft("ordem.ana", "Chapa 3 mm", 0);

    expect(readDraft("ordem.ana", text, 6 * DAY)).not.toBeNull();
    expect(readDraft("ordem.ana", text, 8 * DAY)).toBeNull();
    expect(localStorage.length).toBe(0);
  });

  it("a limpeza tira só os rascunhos vencidos", () => {
    writeDraft("velho", "a", 0);
    writeDraft("novo", "b", 8 * DAY);
    localStorage.setItem("outra-coisa", "fica");

    sweepDrafts(8 * DAY);

    expect(readDraft("velho", text, 8 * DAY)).toBeNull();
    expect(readDraft("novo", text, 8 * DAY)?.value).toBe("b");
    expect(localStorage.getItem("outra-coisa")).toBe("fica");
  });

  it("diz há quanto tempo foi guardado", () => {
    const now = new Date("2026-12-27T12:00:00Z");
    const ago = (ms: number) => draftAge(new Date(now.getTime() - ms), now);

    expect(ago(10_000)).toBe("agora há pouco");
    expect(ago(5 * 60_000)).toBe("há 5 min");
    expect(ago(2 * 60 * 60_000)).toBe("há 2 h");
    expect(ago(DAY)).toBe("ontem");
    expect(ago(3 * DAY)).toBe("há 3 dias");
  });
});
