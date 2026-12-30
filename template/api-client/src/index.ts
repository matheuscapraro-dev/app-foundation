// Fachada do cliente da API. O app importa daqui, nunca de `generated/` direto: assim o gerador
// pode mudar a forma dos arquivos sem espalhar imports quebrados.
export * from "./generated";
export * from "./generated/@tanstack/react-query.gen";
export * as schemas from "./generated/zod.gen";
export { apiUrl, configureApiClient } from "./configure";
export { ApiError, ErrorCode, errorMessage, isUnauthenticated, toApiError, type ProblemBody } from "./errors";
