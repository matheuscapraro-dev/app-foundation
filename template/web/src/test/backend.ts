// O estado da API de mentira e as respostas de erro no formato da API de verdade. Fica separado das
// rotas (server.ts, handlers.ts) para cada arquivo de rotas poder usar sem depender dos outros. O
// estado de um módulo novo entra aqui, com o valor inicial em `resetState`.
import type { AuditState } from "@foundation/testing/audit";
import type { IdentityState } from "@foundation/testing/identity";
import { defaultNotificationPreferences, type NotificationsState } from "@foundation/testing/notifications";
import type { HelpState, ViewsState } from "@foundation/testing/help";
import { emptyLabelCatalog, type LabelsState } from "@foundation/testing/labels";
import type { NotesState } from "@foundation/testing/notes";
import type { SearchState } from "@foundation/testing/search";
import { NOTIFICATION_TOPICS } from "@/features/notifications/topics";
import { MEMBERS, OWNER, SESSIONS } from "./data";

export interface RecordedRequest {
  method: string;
  path: string;
  search: URLSearchParams;
  body: unknown;
}

/** Tudo o que a tela pediu, na ordem, para a prova conferir depois. */
export const requests: RecordedRequest[] = [];

/** As preferências de início: cada tópico do app com o e-mail ligado. */
const startingPreferences = () =>
  defaultNotificationPreferences(
    NOTIFICATION_TOPICS.map((topic) => topic.topic),
    ["email"],
  );

export const backend: IdentityState &
  NotificationsState &
  NotesState &
  LabelsState &
  HelpState &
  ViewsState &
  SearchState &
  AuditState = {
  me: null,
  notifications: [],
  notificationPreferences: startingPreferences(),
  notes: [],
  mentionable: [],
  labelCatalog: emptyLabelCatalog([]),
  savedViews: [],
  setupSteps: [],
  helpState: { setupCardDismissed: false, lastSeenNews: null },
  searchHits: [],
  recordHits: [],
  auditEntries: [],
  sessions: [],
  members: [],
  invitations: [],
  invitationLinks: {},
  pendingSignup: null,
};

/** Volta ao começo: a Ana logada, a equipe e as sessões de exemplo, sem avisos, notas, etiquetas, passos nem nada para a busca achar. */
export function resetState(): void {
  backend.me = structuredClone(OWNER);
  backend.sessions = SESSIONS.map((session) => ({ ...session }));
  backend.members = MEMBERS.map((member) => ({ ...member }));
  backend.invitations = [];
  backend.invitationLinks = {};
  backend.pendingSignup = null;
  backend.notifications = [];
  backend.notificationPreferences = startingPreferences();
  backend.notes = [];
  backend.labelCatalog = emptyLabelCatalog([]);
  backend.savedViews = [];
  backend.canManageSharedViews = true;
  backend.setupSteps = [];
  backend.helpState = { setupCardDismissed: false, lastSeenNews: null };
  backend.searchHits = [];
  backend.recordHits = [];
  backend.auditEntries = [];
  backend.searchForbidden = false;
  backend.mentionable = MEMBERS.map((member) => ({
    id: member.userId,
    name: member.name,
    email: member.email,
  }));
  requests.length = 0;
}

// As respostas de erro no formato da API da plataforma vêm do kit de provas.
export { fieldError, problem, unauthenticated } from "@foundation/testing/api";
