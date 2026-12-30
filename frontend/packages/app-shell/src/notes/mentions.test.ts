import { describe, expect, it } from "vitest";
import { noteSegments, toDraftText, toNoteBody } from "./mentions";

const ANA = { id: "0199a000-0000-7000-8000-00000000000a", name: "Ana" };
const ANA_PAULA = { id: "0199a000-0000-7000-8000-00000000000b", name: "Ana Paula" };
const GONE = "0199a000-0000-7000-8000-00000000000c";

describe("menções na nota", () => {
  it("o texto da API vira pedaços com o nome de hoje, e quem não existe mais fica sem nome", () => {
    expect(noteSegments(`<@${ANA.id}>, fala com <@${GONE}>.`, [ANA])).toEqual([
      { kind: "mention", id: ANA.id, name: "Ana" },
      { kind: "text", text: ", fala com " },
      { kind: "mention", id: GONE, name: null },
      { kind: "text", text: "." },
    ]);
    expect(noteSegments("Sem menção", [])).toEqual([{ kind: "text", text: "Sem menção" }]);
  });

  it("para editar, cada menção vira @Nome", () => {
    expect(toDraftText(`Oi <@${ANA_PAULA.id}> e <@${GONE}>`, [ANA_PAULA])).toBe(
      "Oi @Ana Paula e @pessoa removida",
    );
  });

  it("ao salvar, @Nome de quem foi escolhido vira o id, sem confundir nomes que começam igual", () => {
    expect(toNoteBody("@Ana Paula e @Ana, e @Anabela não", [ANA, ANA_PAULA])).toBe(
      `<@${ANA_PAULA.id}> e <@${ANA.id}>, e @Anabela não`,
    );
  });

  it("um @Nome que ninguém escolheu na lista continua texto", () => {
    expect(toNoteBody("@Ana falou", [])).toBe("@Ana falou");
  });

  it("ida e volta mantêm as mesmas menções", () => {
    const body = `<@${ANA.id}> e <@${ANA_PAULA.id}>: liguem amanhã`;

    expect(toNoteBody(toDraftText(body, [ANA, ANA_PAULA]), [ANA, ANA_PAULA])).toBe(body);
  });
});
