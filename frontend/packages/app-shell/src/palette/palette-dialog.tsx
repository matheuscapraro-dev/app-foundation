import { Fragment, useState } from "react";
import {
  Command,
  CommandDialog,
  CommandEmpty,
  CommandInput,
  CommandList,
  CommandSeparator,
} from "@foundation/ui/components/command";
import {
  setPaletteOpen,
  usePaletteHasLateResults,
  type PaletteSection,
} from "@foundation/app-shell/palette/store";

/** O diálogo da paleta de comandos. Baixado na primeira abertura (ver command-palette.tsx). */
export function PaletteDialog({ open, sections }: { open: boolean; sections: readonly PaletteSection[] }) {
  const [search, setSearch] = useState("");
  const close = () => setPaletteOpen(false);
  const hasLateResults = usePaletteHasLateResults();

  return (
    <CommandDialog open={open} onOpenChange={setPaletteOpen}>
      <Command>
        <CommandInput
          placeholder="Buscar registros, telas e ações..."
          value={search}
          onValueChange={setSearch}
        />
        <CommandList>
          {hasLateResults ? null : <CommandEmpty>Nada encontrado.</CommandEmpty>}
          {sections.map(({ id, Section }, index) => (
            <Fragment key={id}>
              {index > 0 ? <CommandSeparator /> : null}
              <Section close={close} search={search} />
            </Fragment>
          ))}
        </CommandList>
      </Command>
    </CommandDialog>
  );
}
