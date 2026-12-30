import { useEffect, useMemo, useRef } from "react";
import { useMarkNotificationsSeen } from "@foundation/app-shell/notifications/api";
import type { NotificationItem } from "@foundation/app-shell/notifications/types";

/**
 * A lista aberta mostrou os avisos: eles foram vistos, e quem os causou fica sabendo, mesmo que a pessoa
 * não abra nenhum. Pede uma vez por aviso mais novo na lista.
 */
export function useMarkSeenOnShow(items: NotificationItem[]) {
  const seen = useMarkNotificationsSeen();
  const marked = useRef<string | undefined>(undefined);
  const newest = items[0]?.id;
  const unseen = useMemo(() => items.filter((item) => !item.seenAt).map((item) => item.id), [items]);

  useEffect(() => {
    if (!newest || unseen.length === 0 || marked.current === newest) return;
    marked.current = newest;
    seen.mutate(unseen);
  }, [newest, unseen, seen]);
}
