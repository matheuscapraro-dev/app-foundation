import { describe, expect, it } from "vitest";
import { bulkMessage } from "./bulk";

const noun = { one: "cotação", many: "cotações" };
const skip = (title: string) => ({ id: title, title, reason: "Já foi enviada." });

describe("aviso da ação em lote", () => {
  it("conta o que mudou, no singular e no plural", () => {
    expect(bulkMessage({ changed: 1, skipped: [] }, noun)).toBe("1 cotação mudou.");
    expect(bulkMessage({ changed: 3, skipped: [] }, noun)).toBe("3 cotações mudaram.");
  });

  it("diz quem ficou de fora e por quê, e resume quando são muitas", () => {
    expect(bulkMessage({ changed: 2, skipped: [skip("ORC-1")] }, noun)).toBe(
      "2 cotações mudaram; 1 ficou de fora. ORC-1: Já foi enviada.",
    );
    expect(bulkMessage({ changed: 0, skipped: ["A", "B", "C", "D", "E"].map(skip) }, noun)).toBe(
      "Nada mudou em cotações; 5 ficaram de fora. A: Já foi enviada. B: Já foi enviada. C: Já foi enviada. E mais 2.",
    );
  });
});
