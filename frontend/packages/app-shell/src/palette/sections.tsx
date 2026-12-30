// As seções prontas da paleta de comandos: ir para os destinos do menu, os registros do app, a busca no
// conteúdo, a ajuda e a conta. O app junta com as dele (ações, aparência) na ordem que quiser.
import type { Navigation } from "@foundation/app-shell/layout/navigation";
import { AccountSection, GoToSection, HelpSection } from "@foundation/app-shell/palette/section-components";
import type { PaletteSection } from "@foundation/app-shell/palette/store";
import {
  ContentSearchSection,
  type ContentSearchConfig,
} from "@foundation/app-shell/search/content-search-section";
import { OtherAppsSearchSection } from "@foundation/app-shell/search/other-apps-search-section";
import {
  RecordSearchSection,
  type RecordSearchConfig,
} from "@foundation/app-shell/search/record-search-section";

/** "Ir para": os destinos do menu que a pessoa vê. */
export const goToSection = (navigation: Navigation): PaletteSection => ({
  id: "go-to",
  Section: ({ close }) => <GoToSection navigation={navigation} close={close} />,
});

/** A ajuda: "Abrir a ajuda" e, com algo digitado, os artigos. Precisa do `HelpContentContext`. */
export const helpSection: PaletteSection = { id: "help", Section: HelpSection };

export const accountSection: PaletteSection = { id: "account", Section: AccountSection };

/**
 * A busca no conteúdo escrito do app (notas, mensagens, comentários), com algo digitado. Precisa da rota
 * `MapFoundationSearch` na API; quem não pode buscar em nada não vê a seção.
 */
export const contentSearchSection = (config: ContentSearchConfig = {}): PaletteSection => ({
  id: "content-search",
  Section: ({ close, search }) => <ContentSearchSection close={close} search={search} {...config} />,
});

/**
 * Os registros do app pelo código ou pelo nome (o pedido, o orçamento, o fornecedor) e, com o campo
 * vazio, os abertos há pouco. Precisa da rota `MapFoundationRecordSearch` na API; o app passa o ícone de cada
 * tipo. Fica bem logo depois de "Ir para".
 */
export const recordSearchSection = (config: RecordSearchConfig): PaletteSection => ({
  id: "record-search",
  Section: ({ close, search }) => <RecordSearchSection close={close} search={search} {...config} />,
});

/**
 * Os registros achados nos outros apps que a pessoa pode abrir. Precisa de `MapFoundationRecordSearch` com
 * `AddFoundationRecordSearchAcrossApps` na API. Fica bem depois do que é do próprio app.
 */
export const otherAppsSearchSection: PaletteSection = {
  id: "other-apps-search",
  Section: OtherAppsSearchSection,
};
