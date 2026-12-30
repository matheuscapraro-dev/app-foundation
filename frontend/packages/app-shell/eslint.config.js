import { defineConfig, globalIgnores } from "eslint/config";
import { base, react, tailwind } from "@foundation/config/eslint";

export default defineConfig([
  globalIgnores(["dist"]),
  ...base,
  ...react,
  // As classes são as do CSS do pacote de interface, que o app importa.
  ...tailwind("../ui/src/styles/globals.css"),
]);
