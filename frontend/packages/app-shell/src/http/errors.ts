/** Corpo de erro da API: ProblemDetails (RFC 9457) com as extensões `code` e `traceId`. */
export type ProblemBody = {
  status?: number | null;
  title?: string | null;
  detail?: string | null;
  code?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
};

export const ErrorCode = {
  Network: "network.unreachable",
  Validation: "validation.failed",
  NotAuthenticated: "auth.not_authenticated",
  Unexpected: "server.unexpected",
} as const;

const FALLBACK_MESSAGES: Record<number, string> = {
  0: "Não foi possível falar com o servidor. Confira sua conexão e tente de novo.",
  401: "Sua sessão expirou. Entre de novo para continuar.",
  403: "Você não tem permissão para fazer isso.",
  404: "Não encontramos o que você procura.",
  429: "Muitas tentativas em pouco tempo. Aguarde um instante e tente de novo.",
};

const GENERIC_MESSAGE = "Algo deu errado. Tente de novo em instantes.";

/**
 * Erro de uma chamada à API. `code` é estável e serve para decisões no código; `message` vem da
 * API já em português e pode ser mostrada para a pessoa. `status` 0 significa que a requisição
 * nem chegou (sem rede, servidor fora).
 */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly traceId: string | undefined;
  readonly fieldErrors: Readonly<Record<string, string[]>>;

  constructor(status: number, problem: ProblemBody = {}) {
    super(problem.detail || FALLBACK_MESSAGES[status] || GENERIC_MESSAGE);
    this.name = "ApiError";
    this.status = status;
    this.code = problem.code ?? (status >= 500 ? ErrorCode.Unexpected : `http.${status}`);
    this.traceId = problem.traceId;
    this.fieldErrors = problem.errors ?? {};
  }

  /** Erro que um formulário consegue mostrar ao lado dos campos. */
  get hasFieldErrors(): boolean {
    return Object.keys(this.fieldErrors).length > 0;
  }

  /** Versão curta do id do trace, para a pessoa informar ao suporte. */
  get supportCode(): string | undefined {
    return this.traceId?.slice(0, 8);
  }
}

export const isUnauthenticated = (error: unknown): boolean =>
  error instanceof ApiError && error.status === 401;

/** Mensagem segura para mostrar à pessoa, venha o erro de onde vier. */
export function errorMessage(error: unknown): string {
  return error instanceof ApiError ? error.message : GENERIC_MESSAGE;
}

/** Converte o que o cliente gerado lança (corpo JSON, texto ou exceção de rede) em `ApiError`. */
export function toApiError(error: unknown, response: Response | undefined): ApiError {
  if (error instanceof ApiError) {
    return error;
  }

  // Sem resposta: o fetch falhou antes de chegar ao servidor. Cancelamento não é erro de rede.
  if (!response) {
    if (error instanceof DOMException && error.name === "AbortError") {
      throw error;
    }
    return new ApiError(0, { code: ErrorCode.Network });
  }

  const body = error !== null && typeof error === "object" ? (error as ProblemBody) : {};
  return new ApiError(response.status, body);
}
