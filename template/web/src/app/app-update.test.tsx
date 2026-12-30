import { screen, waitFor } from "@testing-library/react";
import { http, HttpResponse } from "msw";
import { afterEach, describe, expect, it, vi } from "vitest";
import { reloadApp } from "@foundation/app-shell/lib/navigation";
import { renderApp, findScreenTitle } from "@/test/render";
import { requestsTo, server } from "@/test/server";

/** A página como sai do build: com a versão dela no cabeçalho (vite/app-version.ts). */
function builtPage(version: string) {
  const meta = document.createElement("meta");
  meta.name = "app-version";
  meta.content = version;
  document.head.append(meta);
}

function published(version: string) {
  server.use(http.get("*/version.json", () => HttpResponse.json({ version })));
}

afterEach(() => {
  document.head.querySelector('meta[name="app-version"]')?.remove();
});

describe("versão nova do app", () => {
  it("avisa quando saiu um deploy e recarrega pelo botão", async () => {
    builtPage("abc123");
    published("def456");
    const { user } = renderApp("/");

    await screen.findByText(/Saiu uma versão nova/);
    await user.click(screen.getByRole("button", { name: "Recarregar" }));

    expect(reloadApp).toHaveBeenCalledOnce();
  });

  it("não avisa quando a versão aberta é a publicada", async () => {
    builtPage("abc123");
    published("abc123");
    renderApp("/");

    await findScreenTitle(/Olá/);
    await waitFor(() => expect(requestsTo("GET", "/version.json")).toHaveLength(1));
    expect(screen.queryByText(/Saiu uma versão nova/)).not.toBeInTheDocument();
  });

  it("em desenvolvimento (sem versão na página) não confere nada", async () => {
    renderApp("/");

    await findScreenTitle(/Olá/);
    expect(requestsTo("GET", "/version.json")).toHaveLength(0);
  });

  it("recarrega sozinho quando uma tela não abre, mas não em sequência", async () => {
    renderApp("/");
    await findScreenTitle(/Olá/);

    const failChunk = () => window.dispatchEvent(new Event("vite:preloadError", { cancelable: true }));
    failChunk();
    failChunk();

    expect(vi.mocked(reloadApp)).toHaveBeenCalledOnce();
  });
});
