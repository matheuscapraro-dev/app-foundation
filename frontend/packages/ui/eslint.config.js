import { defineConfig, globalIgnores } from "eslint/config";
import { base, react, tailwind } from "@foundation/config/eslint";

export default defineConfig([
  globalIgnores(["dist"]),
  ...base,
  ...react,
  ...tailwind("src/styles/globals.css"),
  {
    // Primitivos gerados pelo shadcn: exportam componente e variante juntos e podem ser longos.
    // Ajuste com parcimônia; o que é nosso mora em src/composed.
    files: ["src/components/**"],
    rules: {
      "react-refresh/only-export-components": "off",
      "max-lines": "off",
    },
  },
]);
