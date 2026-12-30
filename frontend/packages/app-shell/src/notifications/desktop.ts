// A notificação do navegador: com a aba em segundo plano, o aviso aparece no sistema. Vale por aparelho:
// a permissão é do navegador, e a escolha fica guardada neste aparelho. Com a aba à vista, quem anuncia é
// o aviso flutuante.

/**
 * - `unsupported`: este navegador não mostra notificações de site (ex.: Chrome no Android sem o app instalado).
 * - `blocked`: a pessoa (ou o navegador) negou a permissão; só se libera nas configurações do site.
 * - `off` / `on`: dá para mostrar; a pessoa escolhe.
 */
export type DesktopNotificationsState = "unsupported" | "blocked" | "off" | "on";

export const DEFAULT_DEVICE_KEY = "foundation.desktop-notifications";

function supported(): boolean {
  return typeof window !== "undefined" && "Notification" in window;
}

function chosen(key: string): boolean {
  try {
    return localStorage.getItem(key) === "on";
  } catch {
    return false;
  }
}

function choose(key: string, on: boolean): void {
  try {
    if (on) localStorage.setItem(key, "on");
    else localStorage.removeItem(key);
  } catch {
    // Sem armazenamento (aba anônima, bloqueado): a escolha vale só agora.
  }
}

export function desktopNotificationsState(key: string = DEFAULT_DEVICE_KEY): DesktopNotificationsState {
  if (!supported()) return "unsupported";
  if (Notification.permission === "denied") return "blocked";
  return Notification.permission === "granted" && chosen(key) ? "on" : "off";
}

function show(title: string, options: NotificationOptions): Notification | null {
  try {
    return new Notification(title, options);
  } catch {
    // O Chrome no Android só mostra notificação por service worker: o construtor recusa.
    return null;
  }
}

/** Guarda a escolha sem perguntar: quem ligou os avisos com o app fechado já deu a permissão. */
export function rememberDesktopNotifications(on: boolean, key: string = DEFAULT_DEVICE_KEY): void {
  choose(key, on);
}

/** Liga: pede a permissão (só num clique da pessoa) e mostra um exemplo, que confirma que este aparelho mostra. */
export async function enableDesktopNotifications(
  key: string = DEFAULT_DEVICE_KEY,
): Promise<DesktopNotificationsState> {
  if (!supported()) return "unsupported";
  const permission =
    Notification.permission === "granted" ? "granted" : await Notification.requestPermission();
  if (permission !== "granted") return desktopNotificationsState(key);

  const sample = show("Pronto: os avisos vão aparecer assim", {
    body: "Quando a aba estiver em segundo plano.",
    tag: "foundation-sample",
  });
  if (!sample) return "unsupported";

  choose(key, true);
  return "on";
}

export function disableDesktopNotifications(key: string = DEFAULT_DEVICE_KEY): DesktopNotificationsState {
  choose(key, false);
  return desktopNotificationsState(key);
}

/** Mostra o aviso no sistema, se a pessoa ligou e a aba não está à vista. Devolve se mostrou. */
export function showDesktopNotification(
  notice: { id: string; title: string; body?: string; onOpen: () => void },
  key: string = DEFAULT_DEVICE_KEY,
): boolean {
  if (desktopNotificationsState(key) !== "on" || document.visibilityState !== "hidden") return false;

  // A mesma tag substitui em vez de empilhar, se o mesmo aviso chegar de novo.
  const notification = show(notice.title, { body: notice.body, tag: notice.id });
  if (!notification) return false;

  notification.onclick = () => {
    window.focus();
    notice.onOpen();
    notification.close();
  };
  return true;
}
