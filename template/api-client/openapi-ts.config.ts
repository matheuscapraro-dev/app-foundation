import { defineConfig } from "@hey-api/openapi-ts";

// Gera tipos, funções por endpoint, `queryOptions` do TanStack Query e esquemas zod a partir do
// contrato que o build da API escreve em api/openapi. Rode com `pnpm gen:api`.
export default defineConfig({
  input: "../api/openapi/templateapp-api.json",
  output: {
    path: "src/generated",
  },
  plugins: ["@hey-api/client-fetch", "@hey-api/typescript", "@hey-api/sdk", "zod", "@tanstack/react-query"],
});
