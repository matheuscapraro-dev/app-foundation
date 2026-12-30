// Os contratos das etiquetas da plataforma (Foundation.Labels, rotas em /api/v1/labels e /api/v1/label-groups).
import type { PaletteColorName } from "@foundation/ui/lib/palette";

export type LabelSelection = "Many" | "One";

/** Um lugar do app onde etiquetas valem (`task`, `project`), com o nome da tela. */
export type LabelScope = { id: string; name: string };

/** Uma etiqueta: solta (`groupId` nulo) ou de um grupo. `usageCount`: em quantos registros ela está. */
export type LabelItem = {
  id: string;
  name: string;
  color: PaletteColorName;
  groupId: string | null;
  usageCount: number;
};

/** Um grupo com regra: onde vale, uma ou várias, obrigatório nos momentos que o app cobra. */
export type LabelGroup = {
  id: string;
  name: string;
  selection: LabelSelection;
  scopes: string[];
  required: boolean;
};

export type LabelCatalog = {
  scopes: LabelScope[];
  groups: LabelGroup[];
  labels: LabelItem[];
  maxPerItem: number;
};

export type LabelInput = { name: string; color: PaletteColorName };

export type LabelGroupInput = {
  name: string;
  selection: LabelSelection;
  scopes: string[];
  required: boolean;
};
