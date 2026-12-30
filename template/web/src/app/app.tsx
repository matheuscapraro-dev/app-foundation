// A composição: o cache do servidor, o roteador, o stream de eventos e o que vale para a tela inteira
// (aparência, avisos).
// Montado uma vez por `main.tsx` e pelas provas, com rede de mentira.
import { QueryClientProvider } from "@tanstack/react-query";
import { RouterProvider } from "@tanstack/react-router";
import { useState } from "react";
import { Toaster } from "@foundation/ui/components/sonner";
import { AppUpdateNotice } from "@/features/app-update/components/app-update-notice";
import { useResolvedTheme } from "@/features/preferences/appearance";
import { ApplyAppearance } from "@/features/preferences/components/apply-appearance";
import { StreamContext } from "@/features/stream/context";
import { createApp } from "./create-app";

type AppInstance = ReturnType<typeof createApp>;

/** `app` só é passado pelas provas, que montam o cache, o roteador e o stream de mentira. */
export function App({ app }: { app?: AppInstance }) {
  const [{ queryClient, router, stream }] = useState(() => app ?? createApp());
  const theme = useResolvedTheme();

  return (
    <QueryClientProvider client={queryClient}>
      <StreamContext value={stream}>
        <ApplyAppearance />
        <AppUpdateNotice />
        <RouterProvider router={router} />
        {/* Embaixo à direita: não cobre o cabeçalho nem os botões de ação das telas. No celular,
            acima da barra de navegação (a variável é 0 quando ela não está na tela). */}
        <Toaster
          theme={theme}
          position="bottom-right"
          closeButton
          offset={{ bottom: "calc(var(--app-bottom-nav-height) + 1.5rem)" }}
          mobileOffset={{ bottom: "calc(var(--app-bottom-nav-height) + 1rem)" }}
        />
      </StreamContext>
    </QueryClientProvider>
  );
}
