/**
 * Um filtro de cache que casa com toda consulta gerada de um tipo (pelo `_id` dela), sejam quais
 * forem os parâmetros e o endereço da API.
 *
 * É assim, e não com a chave inteira, porque a chave gerada (`listChannelsQueryKey()` etc.) inclui o
 * endereço da API (`baseUrl`). Os arquivos de chaves são lidos no carregamento do app, quando os
 * imports rodam, antes de `configureApiClient` definir esse endereço; as consultas da tela são
 * montadas depois. Uma chave inteira montada cedo nunca casaria com a da tela, e a invalidação (depois
 * de uma ação ou por um evento do stream) não releria nada.
 */
export function queryFamily(generatedKey: readonly [{ _id: string }]) {
  return { queryKey: [{ _id: generatedKey[0]._id }] };
}
