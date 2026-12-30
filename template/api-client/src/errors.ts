// Os erros da API são os da casca da plataforma: o mesmo `ApiError` para o cliente gerado e para as
// telas de conta e equipe que vêm de lá (um `instanceof` só no app inteiro).
export {
  ApiError,
  ErrorCode,
  errorMessage,
  isUnauthenticated,
  toApiError,
  type ProblemBody,
} from "@foundation/app-shell/http/errors";
