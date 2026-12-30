import { Outlet } from "@tanstack/react-router";
import { AuthLayout as ShellAuthLayout } from "@foundation/app-shell/screens/auth-layout";
import { Logo } from "@/components/logo";

/** Moldura das telas públicas (entrar, criar conta): a da plataforma, com a marca do app. */
export function AuthLayout() {
  return (
    <ShellAuthLayout logo={<Logo className="text-lg" />}>
      <Outlet />
    </ShellAuthLayout>
  );
}
