import { NoAccessScreen } from "@foundation/app-shell/screens/no-access-screen";

/** Entrou pelo provedor de identidade, mas não está em nenhuma empresa daqui: falta o convite. */
export function NoAccessPage() {
  return <NoAccessScreen />;
}
