import { describe, expect, it } from "vitest";
import type { MentionReceipt, MentionReceiptStatus } from "@foundation/app-shell/notes/types";
import { receiptChipLabel, receiptMoment, receiptSummary, withNames, type PersonReceipt } from "./receipts";

const AT = "2026-10-17T14:00:00Z";

const receipt = (name: string, status: MentionReceiptStatus): PersonReceipt => ({
  userId: name,
  name,
  status,
  notifiedAt: status === "Pending" ? null : AT,
  seenAt: status === "Seen" || status === "Read" ? AT : null,
  readAt: status === "Read" ? AT : null,
  emailedAt: null,
});

describe("o que quem marcou vê das menções", () => {
  it("com uma pessoa, diz o que aconteceu com ela", () => {
    expect(receiptSummary([receipt("Ana", "Pending")])).toEqual({ text: "Avisando Ana…", tone: "pending" });
    expect(receiptSummary([receipt("Ana", "Notified")])).toEqual({
      text: "Aviso entregue a Ana",
      tone: "delivered",
    });
    expect(receiptSummary([receipt("Ana", "Seen")])).toEqual({ text: "Ana viu o aviso", tone: "seen" });
    expect(receiptSummary([receipt("Ana", "Read")])).toEqual({ text: "Ana leu", tone: "read" });
  });

  it("com várias, conta o passo mais adiantado até todas lerem", () => {
    const people = (...statuses: MentionReceiptStatus[]) =>
      statuses.map((status, index) => receipt(`P${index}`, status));

    expect(receiptSummary(people("Pending", "Pending"))?.text).toBe("Avisando…");
    expect(receiptSummary(people("Notified", "Pending"))?.text).toBe("Aviso entregue a 1 de 2");
    expect(receiptSummary(people("Notified", "Notified"))?.text).toBe("Aviso entregue a todos");
    expect(receiptSummary(people("Seen", "Notified", "Notified"))?.text).toBe("Vista por 1 de 3");
    expect(receiptSummary(people("Read", "Seen", "Notified"))).toEqual({
      text: "Lida por 1 de 3",
      tone: "seen",
    });
    expect(receiptSummary(people("Read", "Read"))).toEqual({ text: "Lida por todos", tone: "read" });
  });

  it("quem saiu da equipe sem ler não conta no total", () => {
    expect(receiptSummary([receipt("Ana", "Read"), receipt("Bruno", "NotNotified")])?.text).toBe(
      "Lida por todos",
    );
    expect(receiptSummary([receipt("Ana", "NotNotified")])?.text).toBe("Ana não é mais da equipe");
    expect(receiptSummary([])).toBeNull();
  });

  it("o nome vem das menções da nota, e o momento é o do estado", () => {
    const raw: MentionReceipt = { ...receipt("x", "Seen"), userId: "0199A" };
    const [named] = withNames([raw], [{ id: "0199a", name: "Ana" }]);

    expect(named?.name).toBe("Ana");
    expect(withNames([raw], [])[0]?.name).toBe("pessoa removida");
    expect(receiptMoment(receipt("Ana", "Read"))).toBe(AT);
    expect(receiptMoment(receipt("Ana", "Pending"))).toBeNull();
  });

  it("na pastilha da lista de menções, diz o que falta e quando a pessoa fez alguma coisa", () => {
    const ago = () => "há 2 h";
    expect(receiptChipLabel(receipt("Ana", "Read"), ago)).toBe("leu há 2 h");
    expect(receiptChipLabel(receipt("Ana", "Seen"), ago)).toBe("viu o aviso há 2 h");
    expect(receiptChipLabel(receipt("Ana", "Notified"), ago)).toBe("ainda não viu");
    expect(receiptChipLabel(receipt("Ana", "Pending"), ago)).toBe("avisando…");
    expect(receiptChipLabel(receipt("Ana", "NotNotified"), ago)).toBe("saiu da equipe");
  });
});
