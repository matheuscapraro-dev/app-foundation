// Preparação comum das provas: matchers do DOM, a rede de mentira, limpeza entre testes e o que o
// happy-dom não tem e a tela usa.
import "@testing-library/jest-dom/vitest";
import { cleanup } from "@testing-library/react";
import { afterAll, afterEach, beforeAll, beforeEach, vi } from "vitest";
import { installDomShims, resetBrowserState, settleToasts } from "@foundation/testing/dom";
import { configureApiClient } from "@templateapp/api-client";
import { preferences, readPreferences } from "@/features/preferences/preferences";
import { leaveApp, reloadApp } from "@foundation/app-shell/lib/navigation";
import { resetBackend, server } from "./server";

// Sair do app (ir ao provedor de identidade) é uma navegação de verdade: nas provas só se observa para onde iria.
// A tela de login vai sozinha para lá, então vale para todas as provas.
vi.mock("@foundation/app-shell/lib/navigation", () => ({ leaveApp: vi.fn(), reloadApp: vi.fn() }));

configureApiClient();

// As telas e os diálogos são baixados sob demanda (import dinâmico). Nas provas, o primeiro import
// de cada módulo paga a transformação dele; adiantar todos aqui evita que a primeira prova de cada
// arquivo estoure o tempo de espera por causa disso, e não pede lista para manter.
const screens = import.meta.glob(["../app/**/*.tsx", "../features/**/*.tsx", "!../**/*.test.tsx"]);
// Prazo próprio, maior que o padrão de 10 s: no runner do CI (2 vCPUs, com lint, tipos e build
// rodando ao lado pelo Turborepo) a primeira transformação de todas as telas passou disso, e com a
// página da empresa passou também de 60 s no arquivo que paga a primeira transformação.
beforeAll(async () => {
  await Promise.all([...Object.values(screens).map((load) => load())]);
}, 120_000);

// Rota que a prova não previu é erro: a tela não pode chamar a API "por fora" sem ninguém ver.
beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
beforeEach(() => {
  resetBackend();
  vi.mocked(leaveApp).mockClear();
  vi.mocked(reloadApp).mockClear();
});
afterEach(() => {
  cleanup();
  server.resetHandlers();
  // Largura de monitor, armazenamento, cookie da barra lateral, tema na raiz e os avisos do sonner.
  resetBrowserState();
  // As stores vivem no módulo: uma prova não pode herdar o tema da anterior.
  preferences.setState(() => readPreferences());
});
afterAll(async () => {
  // O aviso fechado sai 200 ms depois: esperar, para o cronômetro não disparar sem a página.
  await settleToasts();
  server.close();
});

installDomShims();
