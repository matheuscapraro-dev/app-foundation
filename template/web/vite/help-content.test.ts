// A ajuda cobre o app inteiro: toda tela da área logada tem artigo, todo link leva a algo que existe,
// todo passeio aponta para elementos que a tela marca, e o que o código pede à ajuda (o ⓘ de um termo,
// o "Saiba mais" de uma lista vazia) existe. Falhou aqui, o texto em help/ ficou para trás.
import { readdirSync, readFileSync, statSync } from "node:fs";
import { join, resolve } from "node:path";
import { describe, expect, it } from "vitest";
import { helpCoverage, loadHelp } from "@foundation/help-content";

// As provas rodam em web.
const SRC = resolve("src");

/** As telas fora da área logada: não têm ajuda (quem está nelas ainda não entrou). */
const PUBLIC_ROUTES = ["/login", "/register", "/no-access", "/signup/finish", "/invite"];

const routerSource = readFileSync(join(SRC, "app/router.tsx"), "utf8");
const routes = [...routerSource.matchAll(/path: "(\/[^"]*)"/g)].map((match) => match[1]!);

function sourceFiles(dir: string): string[] {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) {
      return sourceFiles(path);
    }
    return /\.tsx?$/.test(name) && !/\.test\.tsx?$/.test(name) ? [path] : [];
  });
}

const coverage = helpCoverage(loadHelp(resolve("../help")), {
  routes,
  publicRoutes: PUBLIC_ROUTES,
  code: sourceFiles(SRC)
    .map((file) => readFileSync(file, "utf8"))
    .join("\n"),
});

describe("ajuda", () => {
  it("todo arquivo está no formato e só cita termos e artigos que existem", () => {
    expect(coverage.problems).toEqual([]);
  });

  it("toda tela da área logada tem o seu artigo", () => {
    expect(coverage.screensWithoutArticle).toEqual([]);
  });

  it("as rotas dos artigos e os links para telas existem no roteador", () => {
    expect(coverage.unknownRoutes).toEqual([]);
    expect(coverage.brokenAppLinks).toEqual([]);
  });

  it("os passeios apontam para elementos marcados na tela e o que o código cita existe", () => {
    expect(coverage.missingAnchors).toEqual([]);
    expect(coverage.missingArticles).toEqual([]);
  });
});
