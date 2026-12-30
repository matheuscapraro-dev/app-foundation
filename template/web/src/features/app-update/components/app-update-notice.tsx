import { useAppUpdate } from "../use-app-update";

/** Sem tela própria: o aviso de versão nova sai pelos avisos do app (ver useAppUpdate). */
export function AppUpdateNotice() {
  useAppUpdate();
  return null;
}
