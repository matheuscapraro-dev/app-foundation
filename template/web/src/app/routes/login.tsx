import { getRouteApi } from "@tanstack/react-router";
import { LoginScreen } from "@foundation/app-shell/screens/login-screen";

const route = getRouteApi("/public/login");

/** Entrar: a tela da plataforma, que vai sozinha para o provedor de identidade. */
export function LoginPage() {
  return <LoginScreen search={route.useSearch()} description="Acesse o app da sua empresa." />;
}
