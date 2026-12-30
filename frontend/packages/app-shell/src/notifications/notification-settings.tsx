import { useQuery } from "@tanstack/react-query";
import { useEffect, useRef, type RefObject } from "react";
import { QueryError } from "@foundation/app-shell/components/query-error";
import { notifySuccess } from "@foundation/app-shell/lib/notify";
import {
  notificationPreferencesOptions,
  useUpdateNotificationPreference,
} from "@foundation/app-shell/notifications/api";
import { useNotificationsConfig, visibleTopics } from "@foundation/app-shell/notifications/config";
import { DeviceChoice } from "@foundation/app-shell/notifications/device-settings";
import { SettingSwitch } from "@foundation/app-shell/notifications/setting-switch";
import {
  NOTIFICATION_CHANNELS,
  type NotificationPreferences,
} from "@foundation/app-shell/notifications/types";

/**
 * As preferências de aviso de quem está logado: quais tópicos viram e-mail (se o
 * aviso ficar sem abrir) e a notificação do navegador (deste aparelho). Mudar vale na hora.
 */
export function NotificationSettings({
  email,
  focusOnArrival = false,
}: {
  /** Para onde o e-mail vai, dito na explicação. */
  email: string;
  /** Quem chegou pelo link do e-mail ("escolher quais avisos chegam por e-mail") cai no primeiro interruptor. */
  focusOnArrival?: boolean;
}) {
  const config = useNotificationsConfig();
  const preferences = useQuery(notificationPreferencesOptions);
  const firstSwitch = useRef<HTMLElement>(null);
  const loaded = preferences.isSuccess;
  const topics = visibleTopics(config);

  useEffect(() => {
    if (!focusOnArrival || !loaded) return;
    firstSwitch.current?.scrollIntoView({ block: "center" });
    firstSwitch.current?.focus({ preventScroll: true });
  }, [focusOnArrival, loaded]);

  if (preferences.isError) {
    return (
      <QueryError
        error={preferences.error}
        onRetry={() => void preferences.refetch()}
        title="Não foi possível carregar suas preferências de aviso"
      />
    );
  }

  return (
    <div className="grid gap-6">
      <section aria-labelledby="notification-email-title" className="grid gap-4">
        <div className="grid gap-1">
          <h3 id="notification-email-title" className="text-sm font-semibold">
            Por e-mail
          </h3>
          <p className="text-sm text-muted-foreground">
            Se você não abrir um aviso a tempo, mandamos um e-mail para{" "}
            <span className="font-medium break-all text-foreground">{email}</span>. Avisos seguidos vêm num
            e-mail só.
          </p>
        </div>
        {topics.map((topic, index) => (
          <TopicChoice
            key={topic.topic}
            topic={topic.topic}
            channel={NOTIFICATION_CHANNELS.email}
            data={preferences.data}
            label={topic.label}
            description={topic.description}
            switchRef={index === 0 ? firstSwitch : undefined}
          />
        ))}
      </section>

      <DeviceChoice storageKey={config.deviceStorageKey} />
    </div>
  );
}

function TopicChoice({
  topic,
  channel,
  data,
  label,
  description,
  switchRef,
}: {
  topic: string;
  channel: string;
  data: NotificationPreferences | undefined;
  label: string;
  description: string;
  switchRef?: RefObject<HTMLElement | null>;
}) {
  const update = useUpdateNotificationPreference();
  const checked = data?.topics.find((candidate) => candidate.topic === topic)?.channels[channel];

  return (
    <SettingSwitch
      label={label}
      description={description}
      checked={data ? Boolean(checked) : undefined}
      switchRef={switchRef}
      onChange={(on) =>
        update.mutate(
          { topic, channels: { [channel]: on } },
          {
            onSuccess: () =>
              notifySuccess(
                on
                  ? `Pronto: ${label.toLowerCase()} chega por e-mail.`
                  : `Pronto: ${label.toLowerCase()} não vai mais por e-mail.`,
              ),
          },
        )
      }
    />
  );
}
