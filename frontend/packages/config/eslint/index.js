// Lint compartilhado: o que o TypeScript não pega. Cada pacote monta o seu `eslint.config.js`
// juntando os blocos daqui, então uma regra muda em um lugar só.
import js from "@eslint/js";
import pluginQuery from "@tanstack/eslint-plugin-query";
import pluginRouter from "@tanstack/eslint-plugin-router";
import betterTailwind from "eslint-plugin-better-tailwindcss";
import jsxA11y from "eslint-plugin-jsx-a11y";
import reactHooks from "eslint-plugin-react-hooks";
import reactRefresh from "eslint-plugin-react-refresh";
import globals from "globals";
import tseslint from "typescript-eslint";

const SOURCE_FILES = ["**/*.{ts,tsx,js,mjs}"];

/** Um arquivo que passa disso está fazendo coisa demais: quebre em partes. */
const MAX_LINES = 300;

/** TypeScript e regras gerais. Vale para qualquer pacote. */
export const base = [
  {
    files: SOURCE_FILES,
    extends: [js.configs.recommended, tseslint.configs.recommended],
    languageOptions: { ecmaVersion: 2022, globals: { ...globals.browser, ...globals.node } },
    rules: {
      "@typescript-eslint/no-unused-vars": ["error", { argsIgnorePattern: "^_", varsIgnorePattern: "^_" }],
      "@typescript-eslint/consistent-type-imports": ["error", { fixStyle: "inline-type-imports" }],
      "max-lines": ["error", { max: MAX_LINES, skipBlankLines: true, skipComments: true }],
      "no-restricted-imports": [
        "error",
        {
          patterns: [
            {
              group: ["../../*"],
              message:
                "Importe pelo alias do pacote (`@/` ou `@foundation/...`): caminho relativo que sobe mais de uma pasta quebra ao mover arquivo.",
            },
          ],
        },
      ],
    },
  },
  {
    files: ["**/*.test.{ts,tsx}", "**/test/**"],
    rules: { "max-lines": "off" },
  },
];

/** React: hooks (com as regras do React Compiler), acessibilidade e TanStack Query/Router. */
export const react = [
  {
    files: ["**/*.{ts,tsx}"],
    extends: [
      reactHooks.configs.flat.recommended,
      reactRefresh.configs.vite,
      jsxA11y.flatConfigs.recommended,
      pluginQuery.configs["flat/recommended"],
      pluginRouter.configs["flat/recommended"],
    ],
    rules: {
      // O foco inicial é decidido caso a caso (ex.: primeiro campo de um diálogo recém-aberto).
      "jsx-a11y/no-autofocus": "off",
      // `createLink` (TanStack Router) devolve um componente: é o jeito de criar links tipados.
      "react-refresh/only-export-components": ["error", { extraHOCs: ["createLink"] }],
      // Rótulo que envolve o campo vale; o texto pode estar alguns níveis abaixo (cartões de escolha).
      "jsx-a11y/label-has-associated-control": ["error", { assert: "either", depth: 4 }],
    },
  },
  {
    files: ["**/*.test.{ts,tsx}", "**/test/**"],
    rules: { "react-refresh/only-export-components": "off" },
  },
];

// Cores cruas da paleta do Tailwind (bg-red-500, text-slate-700...). Componentes usam só os
// tokens semânticos (bg-primary, text-muted-foreground, bg-success...), para o tema por cliente
// e o modo escuro funcionarem sem caçar classes.
const RAW_COLOR_CLASS =
  "^(?:[a-z-]+:)*(?:bg|text|border|ring|outline|fill|stroke|from|via|to|divide|decoration|shadow|accent|caret|placeholder)-(?:red|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|fuchsia|pink|rose|slate|gray|zinc|neutral|stone)-\\d{2,3}(?:/\\d+)?$";

/**
 * Tailwind: classes inválidas ou conflitantes, e a regra dura de "zero cor crua".
 * @param {string} entryPoint Caminho do CSS de entrada do Tailwind (onde ficam os @theme).
 */
export function tailwind(entryPoint) {
  return [
    {
      files: ["**/*.{ts,tsx}"],
      plugins: { "better-tailwindcss": betterTailwind },
      settings: { "better-tailwindcss": { entryPoint } },
      rules: {
        "better-tailwindcss/no-conflicting-classes": "error",
        "better-tailwindcss/no-unknown-classes": ["error", { ignore: ["^toaster$", "^cn-.*$", "^group$"] }],
        "better-tailwindcss/no-restricted-classes": [
          "error",
          {
            restrict: [
              {
                pattern: RAW_COLOR_CLASS,
                message: "Cor crua não: use um token semântico (bg-primary, text-muted-foreground...).",
              },
            ],
          },
        ],
      },
    },
  ];
}

export { tseslint };
