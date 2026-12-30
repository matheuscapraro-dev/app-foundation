import { defineConfig } from "vitest/config";

export default defineConfig({
  test: {
    // É uma biblioteca de navegador: os erros leem as respostas do fetch.
    environment: "happy-dom",
    include: ["src/**/*.test.ts"],
    restoreMocks: true,
  },
});
