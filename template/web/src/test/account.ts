// As rotas de conta e equipe da API de mentira: as da plataforma (@foundation/testing), sobre o estado
// do backend daqui (as provas seguem mudando `backend.me`, `backend.members`...).
import { identityHandlers } from "@foundation/testing/identity";
import { backend } from "./backend";
import { ACCOUNT_URL, AGENT, HOME_URL, OWNER } from "./data";

/** Para onde a saída manda o navegador: o fim da sessão no provedor de identidade. */
export const END_SESSION = "https://id.foundation.test/oidc/v1/end_session?client_id=templateapp";

export const accountHandlers = identityHandlers(backend, {
  rolePermissions: {
    Owner: OWNER.permissions,
    Admin: OWNER.permissions,
    Manager: AGENT.permissions,
    Agent: AGENT.permissions,
  },
  authOptions: {
    provider: "foundation",
    name: "provedor de identidade",
    accountUrl: ACCOUNT_URL,
    homeUrl: HOME_URL,
  },
  endSessionUrl: END_SESSION,
});
