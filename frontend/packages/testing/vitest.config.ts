import { fileURLToPath, URL } from "node:url";
import { defineConfig } from "vitest/config";

export default defineConfig({
  // O kit importa a si mesmo pelo nome (`@foundation/testing/...`), como os apps fazem.
  resolve: { alias: { "@foundation/testing": fileURLToPath(new URL("./src", import.meta.url)) } },
  test: {
    environment: "happy-dom",
    include: ["src/**/*.test.ts"],
    restoreMocks: true,
  },
});
