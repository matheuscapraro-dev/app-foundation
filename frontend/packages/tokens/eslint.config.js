import { defineConfig, globalIgnores } from "eslint/config";
import { base } from "@foundation/config/eslint";

export default defineConfig([globalIgnores(["generated", "dist"]), ...base]);
