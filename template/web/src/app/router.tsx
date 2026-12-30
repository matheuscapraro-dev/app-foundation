// Os endereços do app. Roteamento por código (não por arquivo): ver a árvore inteira num lugar só
// vale mais que um gerador.
//
//   /login?redirect=&reason=&error= → entrar pelo provedor de identidade (pública); `error` volta do login
//   /register                  → criar conta no provedor de identidade (pública)
//   /signup/finish             → nome da empresa, depois do 1º login (pública)
//   /no-access                 → entrou pelo provedor de identidade, mas não está em nenhuma empresa (pública)
//   /invite?token=&error=      → aceitar convite pelo link (logado ou não)
//   /                          → início
//   /team                      → equipe e convites
//   /notifications?status=&topic= → a central de avisos: situação (não lidos, arquivados) e tópico
//   /settings                  → a conta: dados, como entrar e sessões (todas as configurações têm o menu ao lado)
//   /settings/notifications    → os avisos (o e-mail dos avisos leva a #avisos; /settings#avisos também chega aqui)
//   /settings/appearance       → a aparência neste aparelho
//   /settings/labels           → as etiquetas da empresa (grupos e soltas)
//   /settings/audit            → a auditoria: tudo o que mudou na empresa (quem, quando e o quê)
//   /settings/setup            → primeiros passos (o que falta para usar o app inteiro)
//
// O servidor de arquivos precisa responder o index.html para qualquer um desses endereços.
import { type QueryClient } from "@tanstack/react-query";
import {
  createRootRouteWithContext,
  createRoute,
  createRouter,
  lazyRouteComponent,
  Outlet,
  redirect,
  type RouterHistory,
} from "@tanstack/react-router";
import { z } from "zod";
import { loadMe } from "@foundation/app-shell/identity/queries";
import { errorSearchSchema, tokenSearchSchema } from "@foundation/app-shell/identity/model";
import { notificationsSearchSchema } from "@/features/notifications/topics";
import { AuthLayout } from "./routes/auth-layout";
import { NotFound, ScreenError, ScreenLoading } from "./routes/states";
import { defaultViewTransition } from "./view-transition";

// Cada tela (e a casca da área logada) é um arquivo baixado só quando a pessoa chega nela: quem
// abre o login não baixa o app inteiro. Passar o mouse num link já adianta o download da tela.
const LoginPage = lazyRouteComponent(() => import("./routes/login"), "LoginPage");
const RegisterPage = lazyRouteComponent(() => import("./routes/register"), "RegisterPage");
const SignupFinishPage = lazyRouteComponent(() => import("./routes/signup-finish"), "SignupFinishPage");
const NoAccessPage = lazyRouteComponent(() => import("./routes/no-access"), "NoAccessPage");
const InvitePage = lazyRouteComponent(() => import("./routes/invitation"), "InvitePage");
const TeamPage = lazyRouteComponent(() => import("./routes/team"), "TeamPage");
const Shell = lazyRouteComponent(() => import("./shell/shell"), "Shell");
const HomePage = lazyRouteComponent(() => import("./routes/home"), "HomePage");
const SettingsArea = lazyRouteComponent(() => import("./routes/settings-layout"), "SettingsArea");
const SettingsPage = lazyRouteComponent(
  () => import("@foundation/app-shell/settings/account-screen"),
  "AccountSettingsScreen",
);
const NotificationSettingsPage = lazyRouteComponent(
  () => import("@foundation/app-shell/settings/account-screen"),
  "NotificationSettingsScreen",
);
const AppearanceSettingsPage = lazyRouteComponent(
  () => import("./routes/settings"),
  "AppearanceSettingsPage",
);
const NotificationsPage = lazyRouteComponent(() => import("./routes/notifications"), "NotificationsPage");
const LabelSettingsPage = lazyRouteComponent(() => import("./routes/label-settings"), "LabelSettingsPage");
const AuditSettingsPage = lazyRouteComponent(() => import("./routes/audit-settings"), "AuditSettingsPage");
const SetupPage = lazyRouteComponent(() => import("@foundation/app-shell/help/setup-screen"), "SetupScreen");

export interface RouterContext {
  queryClient: QueryClient;
}

const root = createRootRouteWithContext<RouterContext>()({
  component: Outlet,
  pendingComponent: ScreenLoading,
  errorComponent: ScreenError,
  notFoundComponent: NotFound,
});

// ---------- Área pública: quem já está logado vai direto para o app ----------

const publicArea = createRoute({
  getParentRoute: () => root,
  id: "public",
  beforeLoad: async ({ context }) => {
    if (await loadMe(context.queryClient)) {
      throw redirect({ to: "/" });
    }
  },
  component: AuthLayout,
});

const loginSearch = z.object({
  /** Para onde voltar depois de entrar. Validado em features/session antes de usar. */
  redirect: z.string().optional().catch(undefined),
  reason: z.enum(["expired", "signed_out"]).optional().catch(undefined),
  ...errorSearchSchema.shape,
});

const login = createRoute({
  getParentRoute: () => publicArea,
  path: "/login",
  validateSearch: loginSearch,
  component: LoginPage,
});

const register = createRoute({
  getParentRoute: () => publicArea,
  path: "/register",
  component: RegisterPage,
});

const noAccess = createRoute({
  getParentRoute: () => publicArea,
  path: "/no-access",
  component: NoAccessPage,
});

const signupFinish = createRoute({
  getParentRoute: () => publicArea,
  path: "/signup/finish",
  component: SignupFinishPage,
});

// ---------- Link do convite: vale com ou sem sessão (pode abrir em outro aparelho) ----------

const linkArea = createRoute({
  getParentRoute: () => root,
  id: "link",
  beforeLoad: async ({ context }) => ({ me: await loadMe(context.queryClient) }),
  component: AuthLayout,
});

const invite = createRoute({
  getParentRoute: () => linkArea,
  path: "/invite",
  validateSearch: tokenSearchSchema,
  component: InvitePage,
});

// ---------- Área logada: nenhuma tela daqui renderiza sem sessão válida ----------

const app = createRoute({
  getParentRoute: () => root,
  id: "app",
  beforeLoad: async ({ context, location }) => {
    const me = await loadMe(context.queryClient);
    if (!me) {
      throw redirect({ to: "/login", search: location.href === "/" ? {} : { redirect: location.href } });
    }
    return { me };
  },
  component: Shell,
});

const home = createRoute({ getParentRoute: () => app, path: "/", component: HomePage });

const team = createRoute({ getParentRoute: () => app, path: "/team", component: TeamPage });

const notifications = createRoute({
  getParentRoute: () => app,
  path: "/notifications",
  validateSearch: notificationsSearchSchema,
  component: NotificationsPage,
});

// As configurações moram numa moldura com o menu sempre à vista (settings-layout); cada assunto é uma página.
const settingsArea = createRoute({
  getParentRoute: () => app,
  id: "settings-area",
  component: SettingsArea,
});

const settings = createRoute({
  getParentRoute: () => settingsArea,
  path: "/settings",
  // O link antigo dos avisos (/settings#avisos) cai na página dos avisos.
  beforeLoad: ({ location }) => {
    if (location.hash === "avisos") throw redirect({ to: "/settings/notifications", hash: "avisos" });
  },
  component: SettingsPage,
});

const notificationSettings = createRoute({
  getParentRoute: () => settingsArea,
  path: "/settings/notifications",
  component: NotificationSettingsPage,
});

const appearanceSettings = createRoute({
  getParentRoute: () => settingsArea,
  path: "/settings/appearance",
  component: AppearanceSettingsPage,
});

const labelSettings = createRoute({
  getParentRoute: () => settingsArea,
  path: "/settings/labels",
  component: LabelSettingsPage,
});

const setup = createRoute({
  getParentRoute: () => settingsArea,
  path: "/settings/setup",
  component: SetupPage,
});

const auditSettings = createRoute({
  getParentRoute: () => settingsArea,
  path: "/settings/audit",
  component: AuditSettingsPage,
});

const routeTree = root.addChildren([
  publicArea.addChildren([login, register, signupFinish, noAccess]),
  linkArea.addChildren([invite]),
  app.addChildren([
    home,
    team,
    notifications,
    settingsArea.addChildren([
      settings,
      notificationSettings,
      appearanceSettings,
      labelSettings,
      auditSettings,
      setup,
    ]),
  ]),
]);

export function createAppRouter(context: RouterContext, history?: RouterHistory) {
  return createRouter({
    routeTree,
    context,
    history,
    // Passar o mouse num link já adianta o carregamento da tela.
    defaultPreload: "intent",
    // Navegação rápida não pisca a tela de carregamento.
    defaultPendingMs: 300,
    scrollRestoration: true,
    // A tela nova entra com uma transição leve (ver view-transition.ts).
    defaultViewTransition,
  });
}

export type AppRouter = ReturnType<typeof createAppRouter>;

declare module "@tanstack/react-router" {
  interface Register {
    router: AppRouter;
  }
}
