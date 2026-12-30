// Visões prontas: atalhos que cada quadro já traz (sem salvar nada na API), para os recortes que
// toda equipe usa. Aplicar uma é o mesmo que aplicar uma visão salva: a URL ganha os parâmetros dela.

/** O que se aplica no quadro: uma visão salva ou uma pronta. */
export type ApplicableView = { id: string; name: string; query: string };

/** Uma visão pronta: o nome e os parâmetros da URL, como uma visão salva guarda. */
export type ViewSuggestion = { key: string; name: string; query: string };

const PREFIX = "pronta-";

/** A visão pronta com cara de visão aplicável; o id marca na URL qual está aplicada. */
export const suggestionView = (suggestion: ViewSuggestion): ApplicableView => ({
  id: `${PREFIX}${suggestion.key}`,
  name: suggestion.name,
  query: suggestion.query,
});

export const isSuggestionId = (id: string | undefined) => id?.startsWith(PREFIX) ?? false;
