import { defineConfig, globalIgnores } from "eslint/config";
import { base, react, tailwind } from "@foundation/config/eslint";

/** Restringe imports de uma pasta, somando-se à regra geral do pacote de configuração. */
const forbid = (files, group, message) => ({
  files,
  rules: {
    "no-restricted-imports": [
      "error",
      {
        patterns: [
          {
            group: ["../../*"],
            message:
              "Importe pelo alias `@/`: caminho relativo que sobe mais de uma pasta quebra ao mover arquivo.",
          },
          { group, message },
        ],
      },
    ],
  },
});

export default defineConfig([
  globalIgnores(["dist", "coverage", "public"]),
  ...base,
  ...react,
  ...tailwind("src/index.css"),

  // A regra de dependência do app: só `app/` junta tudo.
  forbid(
    ["src/lib/**", "src/components/**", "src/hooks/**"],
    ["@/features/*", "@/app/*"],
    "`lib`, `components` e `hooks` são a base: não importam de `features` nem de `app`.",
  ),
  forbid(
    ["src/features/**"],
    ["@/app/*"],
    "Uma feature não conhece o app que a compõe: só `app/` importa de `features`.",
  ),
]);
