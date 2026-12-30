import { SearchIcon } from "lucide-react";
import { useEffect, useState } from "react";
import { Button } from "@foundation/ui/components/button";
import { Kbd } from "@foundation/ui/components/kbd";
import { Hint } from "@foundation/ui/composed/hint";
import { lazyOverlay } from "@foundation/app-shell/components/lazy-overlay";
import {
  loadPaletteDialog,
  togglePalette,
  usePaletteOpen,
  type PaletteSection,
} from "@foundation/app-shell/palette/store";

// O diálogo (com a biblioteca de busca) só é baixado na primeira vez que a paleta abre.
const loadDialog = () => loadPaletteDialog().then((module) => module.PaletteDialog);

type CommandPaletteProps =
  | {
      /**
       * Baixa as seções na primeira abertura (`() => import("./sections").then((m) => m.paletteSections)`):
       * elas puxam a biblioteca de busca, e assim a casca abre sem ela. O jeito preferido.
       */
      loadSections: () => Promise<readonly PaletteSection[]>;
      sections?: never;
    }
  | {
      /** As seções já carregadas (puxam a biblioteca de busca para o carregamento da casca). */
      sections: readonly PaletteSection[];
      loadSections?: never;
    };

/**
 * Paleta de comandos (Ctrl+K / ⌘K): ir para qualquer tela e executar ações sem tirar a mão do teclado.
 * Abre também pelo `PaletteButton` do cabeçalho. Aqui fica só o atalho, que precisa existir desde o
 * começo; as seções são do app (com as prontas de `palette/sections`). Monte uma vez, nos `overlays`
 * da casca.
 */
export function CommandPalette(props: CommandPaletteProps) {
  const open = usePaletteOpen();
  // Montada uma vez: o diálogo e as seções chegam juntos, na primeira abertura.
  const [Dialog] = useState(() =>
    lazyOverlay(async () => {
      const [PaletteDialog, sections] = await Promise.all([
        loadDialog(),
        props.loadSections ? props.loadSections() : props.sections,
      ]);
      return function LoadedPalette({ open: isOpen }: { open: boolean }) {
        return <PaletteDialog open={isOpen} sections={sections} />;
      };
    }),
  );

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key.toLowerCase() === "k" && (event.metaKey || event.ctrlKey)) {
        event.preventDefault();
        togglePalette();
      }
    };

    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, []);

  return <Dialog open={open} />;
}

/** Adianta o download do diálogo; falha aqui não é erro (abrir tenta de novo). */
const preloadDialog = () => void loadDialog().catch(() => undefined);

/** O botão de busca do cabeçalho: abre a paleta, e adianta o download quando o ponteiro chega. */
export function PaletteButton() {
  return (
    <Hint
      label={
        <>
          Buscar <Kbd>Ctrl K</Kbd>
        </>
      }
      side="bottom"
    >
      <Button
        variant="ghost"
        size="icon-sm"
        aria-label="Buscar registros, telas e ações"
        aria-haspopup="dialog"
        aria-keyshortcuts="Control+K Meta+K"
        onClick={togglePalette}
        onPointerEnter={preloadDialog}
        onFocus={preloadDialog}
      >
        <SearchIcon />
      </Button>
    </Hint>
  );
}
