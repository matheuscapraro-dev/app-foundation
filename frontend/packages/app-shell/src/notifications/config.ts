import { createContext, use } from "react";

/** Um tópico de aviso do app, como aparece no filtro da central e nas preferências. */
export type NotificationTopicConfig = {
  /** O tópico registrado no servidor (`NotificationKind.Topic`). */
  topic: string;
  /** Curto, para a pílula do filtro ("Menções", "Para você"). */
  label: string;
  /** Para as preferências: quando chega ("Quando marcarem você numa nota"). */
  description: string;
  /** Escondido do filtro e das preferências de quem não recebe (ex.: só administradores). Padrão: visível. */
  visible?: boolean;
};

export type NotificationsConfig = {
  /** Os tópicos do app, na ordem em que aparecem. */
  topics: NotificationTopicConfig[];
  /** A central de avisos, no front do app. */
  centerPath: string;
  /** As preferências de aviso (onde a tela de configurações mostra `NotificationSettings`). */
  settingsPath: string;
  /** O que dizer quando ainda não houve aviso nenhum ("Quando passarem uma tarefa para você..."). */
  emptyDescription: string;
  /** Para onde a navegação vai (o roteador do app); o aviso leva a `path`. */
  navigate: (path: string) => void;
  /** Links a mais no rodapé do sino ("Menções que fiz"). */
  footerLinks?: { label: string; path: string }[];
  /** A chave do aparelho onde fica a escolha das notificações do navegador. */
  deviceStorageKey?: string;
};

export const NotificationsContext = createContext<NotificationsConfig | null>(null);

export function useNotificationsConfig(): NotificationsConfig {
  const config = use(NotificationsContext);
  if (!config) {
    throw new Error("Os avisos precisam do NotificationsContext com a configuração do app.");
  }
  return config;
}

/** Os tópicos que esta pessoa vê. */
export function visibleTopics(config: NotificationsConfig): NotificationTopicConfig[] {
  return config.topics.filter((topic) => topic.visible !== false);
}

export function topicLabel(config: NotificationsConfig, topic: string): string {
  return config.topics.find((candidate) => candidate.topic === topic)?.label ?? topic;
}
