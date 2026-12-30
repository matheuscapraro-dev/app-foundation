import { afterEach, describe, expect, it, vi } from "vitest";
import { configureApiClient } from "./configure";
import { ApiError, ErrorCode, errorMessage, isUnauthenticated, toApiError } from "./errors";
import { getCurrentUser, listTeam } from "./generated";

describe("ApiError", () => {
  it("usa a mensagem, o código e o trace que a API mandou", () => {
    const error = new ApiError(409, {
      detail: "Já existe uma conta com este e-mail.",
      code: "auth.email_in_use",
      traceId: "0123456789abcdef0123456789abcdef",
    });

    expect(error.message).toBe("Já existe uma conta com este e-mail.");
    expect(error.code).toBe("auth.email_in_use");
    expect(error.supportCode).toBe("01234567");
    expect(error.hasFieldErrors).toBe(false);
  });

  it("expõe os erros por campo de uma falha de validação", () => {
    const error = new ApiError(400, { code: ErrorCode.Validation, errors: { name: ["Informe o nome."] } });

    expect(error.hasFieldErrors).toBe(true);
    expect(error.fieldErrors.name).toEqual(["Informe o nome."]);
  });

  it("tem mensagem em português mesmo quando a resposta não traz corpo", () => {
    expect(new ApiError(403).message).toBe("Você não tem permissão para fazer isso.");
    expect(new ApiError(500).message).toBe("Algo deu errado. Tente de novo em instantes.");
    expect(new ApiError(500).code).toBe(ErrorCode.Unexpected);
    expect(new ApiError(418).code).toBe("http.418");
  });
});

describe("toApiError", () => {
  it("trata exceção sem resposta como falha de rede", () => {
    const error = toApiError(new TypeError("Failed to fetch"), undefined);

    expect(error.status).toBe(0);
    expect(error.code).toBe(ErrorCode.Network);
    expect(error.message).toMatch(/conexão/);
  });

  it("deixa o cancelamento passar como cancelamento, não como erro de rede", () => {
    expect(() => toApiError(new DOMException("cancelado", "AbortError"), undefined)).toThrow(DOMException);
  });

  it("aceita corpo que não é ProblemDetails (ex.: HTML de um proxy)", () => {
    const error = toApiError("<html>502</html>", new Response(null, { status: 502 }));

    expect(error.status).toBe(502);
    expect(error.code).toBe(ErrorCode.Unexpected);
  });
});

describe("errorMessage", () => {
  it("nunca vaza a mensagem técnica de erros que não vieram da API", () => {
    expect(errorMessage(new TypeError("Cannot read properties of undefined"))).toBe(
      "Algo deu errado. Tente de novo em instantes.",
    );
    expect(errorMessage(new ApiError(404, { detail: "Registro não encontrado." }))).toBe(
      "Registro não encontrado.",
    );
  });
});

describe("cliente configurado", () => {
  // Fora do navegador não existe "origem da página", então aqui o endereço é sempre absoluto.
  const API = "https://api.exemplo.com";

  afterEach(() => vi.unstubAllGlobals());

  const respondWith = (body: unknown, status: number) => {
    const fetchMock = vi.fn(async (_request: Request) => Response.json(body, { status }));
    vi.stubGlobal("fetch", fetchMock);
    return fetchMock;
  };

  it("manda o cookie de sessão e chama o endereço da API", async () => {
    const fetchMock = respondWith([], 200);
    configureApiClient({ baseUrl: `${API}/` });

    const { data } = await listTeam();

    const request = fetchMock.mock.calls[0]![0];
    expect(request.url).toBe("https://api.exemplo.com/api/v1/team");
    expect(request.credentials).toBe("include");
    expect(data).toEqual([]);
  });

  it("lança ApiError com o código da API quando a resposta é de erro", async () => {
    respondWith({ status: 401, detail: "Faça login para continuar.", code: "auth.not_authenticated" }, 401);
    configureApiClient({ baseUrl: API });

    const error = await getCurrentUser().catch((caught: unknown) => caught);

    expect(error).toBeInstanceOf(ApiError);
    expect(isUnauthenticated(error)).toBe(true);
    expect((error as ApiError).code).toBe("auth.not_authenticated");
  });

  it("lança ApiError de rede quando o servidor não responde", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () => {
        throw new TypeError("Failed to fetch");
      }),
    );
    configureApiClient({ baseUrl: API });

    const error = await getCurrentUser().catch((caught: unknown) => caught);

    expect((error as ApiError).code).toBe(ErrorCode.Network);
  });
});
