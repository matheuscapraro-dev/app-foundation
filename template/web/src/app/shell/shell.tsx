import { getRouteApi, useRouter } from "@tanstack/react-router";
import { useEffect, useMemo } from "react";
import { HelpContentContext } from "@foundation/app-shell/help/content";
import { AppLayout } from "@foundation/app-shell/layout/app-layout";
import { NotificationsContext, type NotificationsConfig } from "@foundation/app-shell/notifications/config";
import { CommandPalette } from "@foundation/app-shell/palette/command-palette";
import { LogoMark } from "@/components/logo";
import { helpContent } from "@/features/help/content";
import { navigation } from "@/features/navigation/model";
import { DESKTOP_NOTIFICATIONS_KEY } from "@/features/notifications/stream";
import { NOTIFICATIONS_EMPTY_DESCRIPTION, NOTIFICATION_TOPICS } from "@/features/notifications/topics";
import { useStream } from "@/features/stream/context";
import { brand } from "@/lib/brand";
import { HeaderActions } from "./header-actions";
import { ThemeMenuItems } from "./theme-menu-items";

const route = getRouteApi("/app");

// As seções da paleta (com a biblioteca de busca) só chegam na primeira abertura.
const loadPaletteSections = () =>
  import("@/features/palette/sections").then((module) => module.paletteSections);

/**
 * A área logada: a casca da plataforma (barra lateral, cabeçalho, barra de baixo, menu da conta) com
 * o que é do app (destinos, marca, ações do cabeçalho, tema, os avisos, a ajuda, a paleta e o tempo real).
 */
export function Shell() {
  const { me } = route.useRouteContext();
  const stream = useStream();
  const router = useRouter();
  const notifications = useMemo<NotificationsConfig>(
    () => ({
      topics: NOTIFICATION_TOPICS,
      centerPath: "/notifications",
      settingsPath: "/settings/notifications#avisos",
      emptyDescription: NOTIFICATIONS_EMPTY_DESCRIPTION,
      navigate: (path) => void router.navigate({ href: path }),
      deviceStorageKey: DESKTOP_NOTIFICATIONS_KEY,
    }),
    [router],
  );

  // O tempo real vale enquanto a área logada está aberta. Começa da posição que veio com o
  // usuário (lida antes de qualquer tela); ligar de novo com o stream já ligado não faz nada.
  useEffect(() => stream.start(me.streamSeq), [stream, me.streamSeq]);
  useEffect(() => () => stream.stop(), [stream]);

  // Os avisos (o sino no cabeçalho, a central e as preferências) e a ajuda são da casca, com o texto do app.
  return (
    <NotificationsContext value={notifications}>
      <HelpContentContext value={helpContent}>
        <AppLayout
          me={me}
          navigation={navigation}
          brandName={brand.name}
          brandMark={<LogoMark />}
          headerActions={<HeaderActions />}
          userMenuItems={<ThemeMenuItems />}
          overlays={<CommandPalette loadSections={loadPaletteSections} />}
        />
      </HelpContentContext>
    </NotificationsContext>
  );
}
