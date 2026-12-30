import { afterEach, describe, expect, it, vi } from "vitest";
import { apiRequest, apiUrl, configureShellApi } from "./client";
import { ApiError, ErrorCode, isUnauthenticated } from "./errors";

const json = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });

describe("apiRequest", () => {
  afterEach(() => configureShellApi());

  it("manda o cookie, o JSON e o endereço da API, e devolve o corpo", async () => {
    configureShellApi({ baseUrl: "https://api.exemplo.test/" });
    const fetch = vi.spyOn(globalThis, "fetch").mockResolvedValue(json(200, { ok: 1 }));

    const result = await apiRequest<{ ok: number }>("POST", "/api/v1/coisa", { body: { a: 1 } });

    expect(result).toEqual({ ok: 1 });
    const [url, init] = fetch.mock.calls[0]!;
    expect(url).toBe("https://api.exemplo.test/api/v1/coisa");
    expect(init).toMatchObject({ method: "POST", credentials: "include", body: '{"a":1}' });
    expect(apiUrl("/x")).toBe("https://api.exemplo.test/x");
  });

  it("resposta sem corpo vira undefined", async () => {
    vi.spyOn(globalThis, "fetch").mockResolvedValue(new Response(null, { status: 204 }));

    await expect(apiRequest("DELETE", "/api/v1/coisa/1")).resolves.toBeUndefined();
  });

  it("ProblemDetails vira ApiError com o código, a mensagem e os campos", async () => {
    vi.spyOn(globalThis, "fetch").mockResolvedValue(
      json(400, {
        status: 400,
        detail: "Confira os campos.",
        code: "validation.failed",
        traceId: "0123456789abcdef",
        errors: { email: ["Informe um e-mail válido."] },
      }),
    );

    const error = await apiRequest("POST", "/api/v1/coisa").catch((caught: unknown) => caught);

    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({ status: 400, code: "validation.failed", message: "Confira os campos." });
    expect((error as ApiError).fieldErrors).toEqual({ email: ["Informe um e-mail válido."] });
    expect((error as ApiError).supportCode).toBe("01234567");
  });

  it("sessão recusada é reconhecida, e sem corpo a mensagem é a padrão", async () => {
    vi.spyOn(globalThis, "fetch").mockResolvedValue(new Response("", { status: 401 }));

    const error = await apiRequest("GET", "/api/v1/auth/me").catch((caught: unknown) => caught);

    expect(isUnauthenticated(error)).toBe(true);
    expect((error as ApiError).message).toBe("Sua sessão expirou. Entre de novo para continuar.");
  });

  it("sem rede é status 0, e cancelamento sobe como cancelamento", async () => {
    vi.spyOn(globalThis, "fetch").mockRejectedValueOnce(new TypeError("Failed to fetch"));
    await expect(apiRequest("GET", "/x")).rejects.toMatchObject({ status: 0, code: ErrorCode.Network });

    vi.spyOn(globalThis, "fetch").mockRejectedValueOnce(new DOMException("parou", "AbortError"));
    await expect(apiRequest("GET", "/x")).rejects.toMatchObject({ name: "AbortError" });
  });
});
