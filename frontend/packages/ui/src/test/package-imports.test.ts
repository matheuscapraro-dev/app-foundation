import { readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";

// As provas rodam na pasta do pacote (pnpm -r e o vitest partem dela).
const src = join(process.cwd(), "src");

function sources(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap((entry) => {
    const path = join(dir, entry.name);
    if (entry.isDirectory()) return entry.name === "test" ? [] : sources(path);
    return /\.tsx?$/.test(entry.name) && !/\.test\.tsx?$/.test(entry.name) ? [path] : [];
  });
}

describe("o que vai para os apps", () => {
  // O dist sai do tsc sem reescrever caminhos: "./x" sem extensão não resolve no Node (nem nas provas
  // dos apps). Pelo nome do pacote, quem resolve é o "exports", que acrescenta o .js.
  it("importa o próprio pacote pelo nome, nunca por caminho relativo", () => {
    const relative_ = sources(src).flatMap((file) =>
      [...readFileSync(file, "utf8").matchAll(/from "(\.\.?\/[^"]+)"/g)].map(
        (match) => `${relative(src, file)}: ${match[1]}`,
      ),
    );

    expect(relative_).toEqual([]);
  });
});
