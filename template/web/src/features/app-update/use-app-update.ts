import { useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { brand } from "@/lib/brand";
import { reloadApp } from "@foundation/app-shell/lib/navigation";
import { notifyInfo } from "@foundation/app-shell/lib/notify";
import { publishedVersionQuery } from "./api";
import { hasNewVersion, shouldReloadAfterChunkError } from "./model";

const NOTICE_ID = "app-update";
const LAST_CHUNK_RELOAD = "templateapp:chunk-reload-at";

/** A versão desta página, gravada pelo build (vite/app-version.ts). Em desenvolvimento não há. */
function readCurrentVersion(): string | null {
  return document.querySelector<HTMLMetaElement>('meta[name="app-version"]')?.content || null;
}

function readLastChunkReload(): number | null {
  try {
    const value = Number(sessionStorage.getItem(LAST_CHUNK_RELOAD));
    return value > 0 ? value : null;
  } catch {
    return null;
  }
}

function rememberChunkReload(now: number): void {
  try {
    sessionStorage.setItem(LAST_CHUNK_RELOAD, String(now));
  } catch {
    // Sem armazenamento (janela anônima restrita): recarrega mesmo assim.
  }
}

/**
 * Mantém a pessoa na versão publicada: avisa quando sai um deploy (com o botão "Recarregar") e,
 * se uma tela não abre porque os arquivos antigos já saíram do servidor, recarrega sozinho.
 */
export function useAppUpdate(): void {
  const [current] = useState(readCurrentVersion);
  const { data: published = null } = useQuery(publishedVersionQuery(current !== null));
  const outdated = hasNewVersion(current, published);

  useEffect(() => {
    if (!outdated) return;
    notifyInfo(`Saiu uma versão nova do ${brand.name}`, {
      id: NOTICE_ID,
      persistent: true,
      description: "Recarregue a página para usar a mais recente.",
      action: { label: "Recarregar", onClick: reloadApp },
    });
  }, [outdated]);

  useEffect(() => {
    // O Vite dispara este evento quando o import de uma tela falha.
    const onPreloadError = (event: Event) => {
      const now = Date.now();
      if (!shouldReloadAfterChunkError(readLastChunkReload(), now)) return;
      event.preventDefault();
      rememberChunkReload(now);
      reloadApp();
    };
    window.addEventListener("vite:preloadError", onPreloadError);
    return () => window.removeEventListener("vite:preloadError", onPreloadError);
  }, []);
}
