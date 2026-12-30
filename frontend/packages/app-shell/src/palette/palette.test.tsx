import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { CommandGroup, CommandItem } from "@foundation/ui/components/command";
import { describe, expect, it, vi } from "vitest";
import { renderScreen, someone } from "@foundation/app-shell/test/render";
import { CommandPalette } from "./command-palette";
import type { PaletteSection } from "./store";

function Actions({ close }: { close: () => void }) {
  return (
    <CommandGroup heading="Ações">
      <CommandItem value="Nova tarefa" onSelect={close}>
        Nova tarefa
      </CommandItem>
    </CommandGroup>
  );
}

describe("paleta de comandos", () => {
  it("baixa as seções só na primeira abertura, pelo Ctrl K", async () => {
    const loadSections = vi.fn(() =>
      Promise.resolve<PaletteSection[]>([{ id: "actions", Section: Actions }]),
    );
    const user = userEvent.setup();
    renderScreen(<CommandPalette loadSections={loadSections} />, { me: someone });

    expect(loadSections).not.toHaveBeenCalled();
    await user.keyboard("{Control>}k{/Control}");

    expect(await screen.findByRole("option", { name: "Nova tarefa" })).toBeInTheDocument();
    expect(loadSections).toHaveBeenCalledTimes(1);
  });
});
