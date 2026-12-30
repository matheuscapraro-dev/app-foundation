import { useState, type ReactNode } from "react";
import { notifyFailure, notifySuccess } from "@foundation/app-shell/lib/notify";
import {
  DEFAULT_DEVICE_KEY,
  desktopNotificationsState,
  disableDesktopNotifications,
  enableDesktopNotifications,
  type DesktopNotificationsState,
} from "@foundation/app-shell/notifications/desktop";
import { SettingSwitch } from "@foundation/app-shell/notifications/setting-switch";

/** Neste aparelho: a notificação do navegador quando a aba está em segundo plano. */
export function DeviceChoice({ storageKey = DEFAULT_DEVICE_KEY }: { storageKey?: string }) {
  return <DesktopNotificationsChoice storageKey={storageKey} />;
}

function DeviceSection({ children }: { children: ReactNode }) {
  return (
    <section aria-labelledby="notification-device-title" className="grid gap-4">
      <h3 id="notification-device-title" className="text-sm font-semibold">
        Neste aparelho
      </h3>
      {children}
    </section>
  );
}

function DesktopNotificationsChoice({ storageKey }: { storageKey: string }) {
  const [state, setState] = useState<DesktopNotificationsState>(() => desktopNotificationsState(storageKey));
  const [asking, setAsking] = useState(false);

  const description: Record<DesktopNotificationsState, ReactNode> = {
    on: "Com o app em outra aba ou minimizado, os avisos aparecem no canto da tela.",
    off: "Com o app em outra aba ou minimizado, os avisos aparecem no canto da tela. O navegador vai pedir permissão.",
    blocked:
      "O navegador está bloqueando as notificações deste site. Para ligar, libere nas configurações do site (o cadeado ao lado do endereço) e volte aqui.",
    unsupported:
      "Este navegador não mostra notificações de site. No celular, os avisos ficam no sino e no e-mail.",
  };

  return (
    <DeviceSection>
      <SettingSwitch
        label="Notificações do navegador"
        description={description[state]}
        checked={state === "on"}
        disabled={asking || state === "blocked" || state === "unsupported"}
        onChange={async (on) => {
          if (!on) {
            setState(disableDesktopNotifications(storageKey));
            return;
          }
          setAsking(true);
          try {
            const next = await enableDesktopNotifications(storageKey);
            setState(next);
            if (next === "on") notifySuccess("Pronto: os avisos aparecem mesmo com o app em segundo plano.");
            else if (next === "blocked")
              notifyFailure("O navegador não deu permissão para mostrar notificações.");
            else if (next === "unsupported") notifyFailure("Este navegador não mostra notificações de site.");
          } finally {
            setAsking(false);
          }
        }}
      />
    </DeviceSection>
  );
}
