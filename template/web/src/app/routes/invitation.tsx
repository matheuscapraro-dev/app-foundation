import { getRouteApi } from "@tanstack/react-router";
import { InviteScreen } from "@foundation/app-shell/screens/invite-screen";

const route = getRouteApi("/link/invite");

/** O link do convite. Funciona logado (entra com a conta atual) ou não (cria conta ou entra). */
export function InvitePage() {
  const { token, error } = route.useSearch();
  const { me } = route.useRouteContext();
  return <InviteScreen token={token} error={error} signedInAs={me?.email ?? null} />;
}
