import { queryOptions } from "@tanstack/react-query";
import { appVersionQueryKey } from "./keys";
import { parsePublishedVersion } from "./model";

/** De quanto em quanto tempo o app aberto confere se saiu um deploy (e também ao voltar para a aba). */
const CHECK_INTERVAL_MS = 5 * 60_000;

/** A versão publicada. Vem da origem do front, não da API, e nunca do cache do navegador. */
async function fetchPublishedVersion(): Promise<string | null> {
  const response = await fetch("/version.json", { cache: "no-store" });
  if (!response.ok) throw new Error(`version.json respondeu ${response.status}`);
  return parsePublishedVersion(await response.json());
}

/** Sem versão na página (desenvolvimento, provas), não confere nada. */
export const publishedVersionQuery = (enabled: boolean) =>
  queryOptions({
    queryKey: appVersionQueryKey,
    queryFn: fetchPublishedVersion,
    enabled,
    staleTime: 60_000,
    refetchInterval: CHECK_INTERVAL_MS,
    refetchOnWindowFocus: true,
    // Falhou (sem internet, deploy no meio): tenta de novo na próxima conferência, sem aviso de erro.
    retry: false,
  });
