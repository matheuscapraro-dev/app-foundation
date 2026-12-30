// As seções da paleta de comandos (Ctrl+K), na ordem em que aparecem: as prontas da casca e as do app.
// Uma ação global nova (criar um registro de um módulo) entra numa seção "Ações" aqui.
import { StickyNoteIcon } from "lucide-react";
import {
  accountSection,
  contentSearchSection,
  goToSection,
  helpSection,
  otherAppsSearchSection,
  recordSearchSection,
} from "@foundation/app-shell/palette/sections";
import type { PaletteSection } from "@foundation/app-shell/palette/store";
import { navigation } from "@/features/navigation/model";
import { AppearanceSection } from "./appearance-section";

export const paletteSections: PaletteSection[] = [
  goToSection(navigation),
  // Os registros do app pelo código ou pelo nome, e os abertos há pouco (o servidor acha; aqui só o ícone
  // de cada tipo, pelo `Kind` do IRecordSource: `{ order: ClipboardListIcon }`).
  recordSearchSection({ app: "templateapp", icons: {} }),
  // A busca no que a equipe escreveu (as notas e os tipos que o app registrar em Infrastructure/Search).
  contentSearchSection({ kinds: { note: { label: "Nota", icon: StickyNoteIcon } } }),
  // O mesmo texto nos outros apps que a pessoa pode abrir.
  otherAppsSearchSection,
  helpSection,
  { id: "appearance", Section: AppearanceSection },
  accountSection,
];
