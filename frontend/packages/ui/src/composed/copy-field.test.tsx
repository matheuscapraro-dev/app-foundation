import { fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { CopyField } from "./copy-field";

describe("CopyField", () => {
  afterEach(() => vi.restoreAllMocks());

  it("mostra o valor inteiro e copia com um clique, confirmando no botão", async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    vi.spyOn(navigator, "clipboard", "get").mockReturnValue({ writeText } as unknown as Clipboard);
    render(<CopyField label="URL de callback" value="https://app.test/webhook" />);

    expect(screen.getByText("https://app.test/webhook")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Copiar URL de callback" }));

    expect(writeText).toHaveBeenCalledWith("https://app.test/webhook");
    expect(await screen.findByRole("button", { name: "URL de callback copiado" })).toBeInTheDocument();
  });
});
