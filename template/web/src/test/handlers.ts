// As rotas da API de mentira, sem o servidor do Node: as provas (server.ts) e a conferência de tela
// no navegador (um service worker do MSW) usam a mesma lista. Rotas de um módulo novo entram aqui.
import { auditHandlers } from "@foundation/testing/audit";
import { helpHandlers, viewHandlers } from "@foundation/testing/help";
import { labelHandlers } from "@foundation/testing/labels";
import { noteHandlers } from "@foundation/testing/notes";
import { notificationHandlers } from "@foundation/testing/notifications";
import { searchHandlers } from "@foundation/testing/search";
import { accountHandlers, END_SESSION } from "./account";
import { backend } from "./backend";

export { END_SESSION };

export const handlers = [
  // Conta e equipe (quem sou eu, saída, cadastro, sessões, membros, convites): as rotas da plataforma.
  ...accountHandlers,
  // Avisos (sino, central, preferências): as rotas da plataforma.
  ...notificationHandlers(backend),
  // Notas (lista de um registro, escrever, menções, arquivos): as rotas da plataforma.
  ...noteHandlers(backend),
  // Etiquetas, visões salvas e a ajuda (primeiros passos, novidades vistas): as rotas da plataforma.
  ...labelHandlers(backend),
  ...viewHandlers(backend),
  ...helpHandlers(backend),
  ...searchHandlers(backend),
  // A auditoria de mudanças (a trilha, o resumo e restaurar): as rotas da plataforma.
  ...auditHandlers(backend),
];
