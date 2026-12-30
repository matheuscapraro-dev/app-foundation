import { fileURLToPath, URL } from "node:url";
import { defineConfig } from "vitest/config";

export default defineConfig({
  // O pacote importa a si mesmo pelo nome (`@foundation/app-shell/...`), como os apps fazem.
  resolve: { alias: { "@foundation/app-shell": fileURLToPath(new URL("./src", import.meta.url)) } },
  test: {
    environment: "happy-dom",
    include: ["src/**/*.test.{ts,tsx}"],
    setupFiles: ["src/test/setup.ts"],
    css: false,
    restoreMocks: true,
    // Com o `pnpm check` e outras provas ao lado, uma tela passa dos 5 s padrão sem haver defeito.
    testTimeout: 30_000,
  },
});
