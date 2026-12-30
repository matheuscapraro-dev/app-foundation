import { mkdirSync, mkdtempSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { helpCoverage, loadHelp } from "./index";

/** Uma pasta de ajuda de prova com os arquivos dados (`"terms/task.md": "..."`). */
function helpFolder(files: Record<string, string>): string {
  const root = mkdtempSync(join(tmpdir(), "help-"));
  for (const [path, text] of Object.entries(files)) {
    mkdirSync(join(root, path.split("/")[0]!), { recursive: true });
    writeFileSync(join(root, path), text);
  }
  return root;
}

const article = (header: string, body = "Texto.") => `---\n${header}\n---\n${body}\n`;

describe("ajuda do app", () => {
  it("compila os artigos com termos, links da ajuda e do app, e o passeio", () => {
    const help = loadHelp(
      helpFolder({
        "terms/task.md": article("title: Tarefa\nsummary: Um trabalho a fazer."),
        "screens/tasks.md": article(
          "title: Tarefas\nsummary: A lista.\nroutes: [/tasks]",
          "Cada [[task]] tem dono. Veja [como criar](help:tasks/create-task) e [a lista](app:/tasks).",
        ),
        "tasks/create-task.md": article(
          'title: Criar uma tarefa\nsummary: "Passo a passo: rápido."\ntour:\n  - anchor: tasks.new\n    title: Nova\n    body: Clique aqui.',
        ),
        "news/2026-10-25-labels.md": article("title: Etiquetas\nsummary: Chegaram.\ndate: 2026-10-25"),
      }),
    );

    expect(help.problems).toEqual([]);
    expect(help.entries.map((entry) => entry.id)).toEqual([
      "screens/tasks",
      "tasks/create-task",
      "terms/task",
      "news/2026-10-25-labels",
    ]);
    const html = help.articles.get("screens/tasks")!.html;
    expect(html).toContain('<a href="#" data-help-link="terms/task">Tarefa</a>');
    expect(html).toContain('data-help-link="tasks/create-task"');
    expect(html).toContain('<a href="/tasks" data-app-link>a lista</a>');
    expect(help.entries.find((entry) => entry.id === "tasks/create-task")?.hasTour).toBe(true);

    const coverage = helpCoverage(help, {
      routes: ["/", "/tasks", "/login"],
      publicRoutes: ["/login"],
      code: '<div data-help="tasks.new" /> <TermTip term="task" /> helpArticle("tasks/sumiu")',
    });
    expect(coverage.screensWithoutArticle).toEqual(["/"]);
    expect(coverage.missingAnchors).toEqual([]);
    expect(coverage.missingArticles).toEqual(["tasks/sumiu"]);
    expect(coverage.brokenAppLinks).toEqual([]);
  });

  it("aponta cabeçalho fora do formato, termo que não existe e link para fora do app", () => {
    const help = loadHelp(
      helpFolder({
        "screens/home.md": article(
          "title: Início\nsummary: O dia.",
          "Veja [[nada]] e [o site](https://exemplo.test).",
        ),
        "news/sem-data.md": article("title: Novidade\nsummary: Sem dia."),
        "terms/Errado.md": article("title: X\nsummary: Y.\nextra: 1"),
      }),
    );

    expect(help.problems).toEqual([
      "screens/home: artigo de tela precisa de routes",
      expect.stringContaining("terms/Errado: o nome do arquivo"),
      expect.stringContaining("terms/Errado: cabeçalho fora do formato"),
      "news/sem-data: novidade precisa de date",
      "screens/home: o termo [[nada]] não existe em help/terms",
      'screens/home: link "https://exemplo.test" não é help: nem app: (a ajuda não leva para fora do app)',
    ]);
  });
});
