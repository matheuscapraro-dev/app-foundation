// A ajuda do app sai dos arquivos Markdown de uma pasta do app (`help/`), lidos no build:
//
//   • `virtual:help-index`: o índice (título, resumo, rotas, permissão, palavras), pequeno, baixado
//     junto com o painel e a busca;
//   • `virtual:help-article:<id>`: o corpo de cada artigo já em HTML (e o passeio, se houver), um
//     pedaço por artigo, baixado só quando ele abre.
//
// O navegador não carrega parser de Markdown. Um cabeçalho fora do formato, ou um texto que cita um
// termo ou artigo inexistente, quebra o build (e a prova do app, com `helpCoverage`).
import { readdirSync, readFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { Marked } from "marked";
import { parse as parseYaml } from "yaml";
import type { Plugin } from "vite";
import { z } from "zod";

export const HELP_KINDS = ["screens", "tasks", "terms", "news"] as const;
type HelpKind = (typeof HELP_KINDS)[number];

const tourStep = z.object({ anchor: z.string().min(1), title: z.string().min(1), body: z.string().min(1) });

const frontmatter = z
  .object({
    title: z.string().min(1).max(80),
    summary: z.string().min(1).max(240),
    routes: z.array(z.string().startsWith("/")).default([]),
    permission: z.string().optional(),
    keywords: z.array(z.coerce.string()).default([]),
    date: z.iso.date().optional(),
    tour: z.array(tourStep).optional(),
  })
  .strict();

export type HelpEntry = {
  id: string;
  kind: HelpKind;
  title: string;
  summary: string;
  routes: string[];
  permission?: string;
  keywords: string[];
  date?: string;
  hasTour?: boolean;
};
export type TourStep = z.infer<typeof tourStep>;
export type HelpArticle = { html: string; tour?: TourStep[] };

export type HelpContent = {
  entries: HelpEntry[];
  articles: Map<string, HelpArticle>;
  /** Os links `app:` de cada artigo (a prova confere que a rota existe). */
  appLinks: Map<string, string[]>;
  /** O que está errado, com o arquivo. Vazio quando está tudo certo. */
  problems: string[];
};

const escapeHtml = (text: string) =>
  text.replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;").replaceAll('"', "&quot;");

function splitFrontmatter(source: string): { data: unknown; body: string } | null {
  const match = /^---\r?\n([\s\S]*?)\r?\n---\r?\n?([\s\S]*)$/.exec(source);
  return match ? { data: parseYaml(match[1]!), body: match[2]! } : null;
}

/** Lê e confere toda a ajuda. `root` é a pasta `help/`. */
export function loadHelp(root: string): HelpContent {
  const problems: string[] = [];
  const raw: { id: string; kind: HelpKind; data: z.infer<typeof frontmatter>; body: string }[] = [];

  for (const kind of HELP_KINDS) {
    let files: string[];
    try {
      files = readdirSync(join(root, kind)).filter((file) => file.endsWith(".md"));
    } catch {
      continue;
    }
    for (const file of files.sort()) {
      const id = `${kind}/${file.slice(0, -3)}`;
      if (!/^[a-z0-9-]+$/.test(file.slice(0, -3))) {
        problems.push(`${id}: o nome do arquivo é em minúsculas, com hífen`);
      }
      let parts: ReturnType<typeof splitFrontmatter>;
      try {
        parts = splitFrontmatter(readFileSync(join(root, kind, file), "utf8"));
      } catch (error) {
        problems.push(`${id}: cabeçalho não é YAML válido: ${(error as Error).message.split("\n")[0]}`);
        continue;
      }
      if (!parts) {
        problems.push(`${id}: falta o cabeçalho (--- no começo e no fim)`);
        continue;
      }
      const parsed = frontmatter.safeParse(parts.data);
      if (!parsed.success) {
        problems.push(
          `${id}: cabeçalho fora do formato: ${parsed.error.issues.map((issue) => `${issue.path.join(".")} ${issue.message}`).join("; ")}`,
        );
        continue;
      }
      if (kind === "screens" && parsed.data.routes.length === 0) {
        problems.push(`${id}: artigo de tela precisa de routes`);
      }
      if (kind === "news" && !parsed.data.date) {
        problems.push(`${id}: novidade precisa de date`);
      }
      if (parsed.data.tour && kind !== "tasks") {
        problems.push(`${id}: só "Como fazer" tem passeio`);
      }
      raw.push({ id, kind, data: parsed.data, body: parts.body });
    }
  }

  const titles = new Map(raw.map((item) => [item.id, item.data.title]));
  const articles = new Map<string, HelpArticle>();
  const appLinks = new Map<string, string[]>();

  for (const item of raw) {
    const links: string[] = [];
    // [[termo]] e [[termo|texto]] viram links da ajuda para o glossário (o Markdown monta o link; HTML
    // escrito à mão seria escapado).
    const body = item.body.replace(
      /\[\[([a-z0-9-]+)(?:\|([^\]]+))?\]\]/g,
      (_, slug: string, label?: string) => {
        const target = `terms/${slug}`;
        if (!titles.has(target)) {
          problems.push(`${item.id}: o termo [[${slug}]] não existe em help/terms`);
        }
        const text = label ?? titles.get(target) ?? slug;
        // O termo que não existe fica só como texto (o problema já foi apontado acima).
        return titles.has(target) ? `[${text.replace(/[[\]]/g, "\\$&")}](help:${target})` : text;
      },
    );

    const marked = new Marked({
      gfm: true,
      renderer: {
        link({ href, tokens }) {
          const text = this.parser.parseInline(tokens);
          if (href.startsWith("help:")) {
            const target = href.slice(5);
            if (!titles.has(target)) {
              problems.push(`${item.id}: o artigo ${target} não existe`);
            }
            return `<a href="#" data-help-link="${escapeHtml(target)}">${text}</a>`;
          }
          if (href.startsWith("app:")) {
            links.push(href.slice(4));
            return `<a href="${escapeHtml(href.slice(4))}" data-app-link>${text}</a>`;
          }
          problems.push(
            `${item.id}: link "${href}" não é help: nem app: (a ajuda não leva para fora do app)`,
          );
          return text;
        },
        image() {
          problems.push(`${item.id}: a ajuda não tem imagens`);
          return "";
        },
        html({ text }) {
          // A ajuda não aceita HTML: o que vier escrito assim aparece como texto.
          return escapeHtml(text);
        },
      },
    });

    articles.set(item.id, { html: marked.parse(body, { async: false }), tour: item.data.tour });
    appLinks.set(item.id, links);
  }

  const entries: HelpEntry[] = raw.map(({ id, kind, data }) => ({
    id,
    kind,
    title: data.title,
    summary: data.summary,
    routes: data.routes,
    ...(data.permission ? { permission: data.permission } : {}),
    keywords: data.keywords,
    ...(data.date ? { date: data.date } : {}),
    ...(data.tour ? { hasTour: true } : {}),
  }));

  return { entries, articles, appLinks, problems };
}

const INDEX_ID = "virtual:help-index";
/** Só o dia da última novidade: o ponto no botão de ajuda, sem baixar o índice. */
const LATEST_NEWS_ID = "virtual:help-latest-news";
const ARTICLE_PREFIX = "virtual:help-article:";
// O id do artigo vira o nome do pedaço: sem a barra, "screens/home" não se confunde com a tela home.
const moduleName = (articleId: string) => `${ARTICLE_PREFIX}help-${articleId.replace("/", "-")}`;

/** O plugin do Vite. `root` é a pasta `help/`. */
export function helpContent(root: string): Plugin {
  const dir = resolve(root);
  let content: HelpContent | undefined;
  const load = () => (content ??= loadHelp(dir));

  return {
    name: "foundation:help-content",
    buildStart() {
      const { problems } = load();
      if (problems.length > 0) {
        this.error(
          `A ajuda (help/) tem problemas:\n${problems.map((problem) => `  • ${problem}`).join("\n")}`,
        );
      }
      this.addWatchFile(dir);
    },
    resolveId(id) {
      return id === INDEX_ID || id === LATEST_NEWS_ID || id.startsWith(ARTICLE_PREFIX)
        ? `\0${id}`
        : undefined;
    },
    load(id) {
      if (id === `\0${LATEST_NEWS_ID}`) {
        const dates = load()
          .entries.flatMap((entry) => (entry.date ? [entry.date] : []))
          .sort();
        return `export const latestNews = ${JSON.stringify(dates.at(-1) ?? null)};\n`;
      }
      if (id === `\0${INDEX_ID}`) {
        const { entries, articles } = load();
        const loaders = [...articles.keys()]
          .map(
            (articleId) =>
              `  ${JSON.stringify(articleId)}: () => import(${JSON.stringify(moduleName(articleId))}),`,
          )
          .join("\n");
        return `export const entries = ${JSON.stringify(entries)};\nexport const articles = {\n${loaders}\n};\n`;
      }
      if (id.startsWith(`\0${ARTICLE_PREFIX}`)) {
        const articles = load().articles;
        const articleId = [...articles.keys()].find((candidate) => `\0${moduleName(candidate)}` === id);
        const article = articleId ? articles.get(articleId) : undefined;
        return `export default ${JSON.stringify(article ?? { html: "" })};\n`;
      }
      return undefined;
    },
    configureServer(server) {
      server.watcher.add(dir);
      server.watcher.on("all", (_event, path) => {
        if (!resolve(path).startsWith(dir)) {
          return;
        }
        content = undefined;
        for (const module of server.moduleGraph.idToModuleMap.values()) {
          if (module.id?.startsWith("\0virtual:help-")) {
            server.moduleGraph.invalidateModule(module);
          }
        }
        server.ws.send({ type: "full-reload" });
      });
    },
  };
}

/** O que a prova do app compara com a ajuda: as rotas do roteador e o código das telas. */
export type HelpCoverageInput = {
  /** As rotas do roteador, como no código (`/tasks/$taskId`). */
  routes: readonly string[];
  /** As rotas fora da área logada, que não têm ajuda (entrar, criar conta, convite). */
  publicRoutes?: readonly string[];
  /** O código das telas (os arquivos juntos), onde estão os `data-help`, os `TermTip` e os `helpArticle(...)`. */
  code: string;
};

/** Cada lista é o que está errado; tudo vazio quer dizer que a ajuda cobre o app. */
export type HelpCoverage = {
  problems: string[];
  /** Telas da área logada sem artigo em `screens/`. */
  screensWithoutArticle: string[];
  /** Rotas citadas nos artigos que não existem no roteador. */
  unknownRoutes: string[];
  /** Links `app:` que não levam a uma rota. */
  brokenAppLinks: string[];
  /** Passos de passeio cuja âncora (`data-help`) não está no código. */
  missingAnchors: string[];
  /** Termos (`<TermTip term>`) e artigos (`helpArticle("...")`) que o código cita e não existem. */
  missingArticles: string[];
};

/** Confere a ajuda contra o app: a prova do app falha em qualquer lista que não vier vazia. */
export function helpCoverage(
  help: HelpContent,
  { routes, publicRoutes = [], code }: HelpCoverageInput,
): HelpCoverage {
  const matchesRoute = (href: string) => {
    const path = href.split(/[?#]/)[0]!;
    return routes.some((route) => new RegExp(`^${route.replace(/\$[A-Za-z]+/g, "[^/]+")}$`).test(path));
  };
  const covered = new Set(
    help.entries.filter((entry) => entry.kind === "screens").flatMap((entry) => entry.routes),
  );
  // data-help="x" ou data-help={condição ? "x" : undefined}
  const anchors = new Set(
    [...code.matchAll(/data-help=(?:"([^"]+)"|\{[^}]*?"([^"]+)")/g)].map((match) => match[1] ?? match[2]),
  );
  const ids = new Set(help.entries.map((entry) => entry.id));
  const cited = [
    ...[...code.matchAll(/<TermTip[^>]*\sterm="([a-z0-9-]+)"/g)].map((match) => `terms/${match[1]}`),
    ...[...code.matchAll(/helpArticle\("([a-z]+\/[a-z0-9-]+)"\)/g)].map((match) => match[1]!),
  ];

  return {
    problems: help.problems,
    screensWithoutArticle: routes.filter((route) => !publicRoutes.includes(route) && !covered.has(route)),
    unknownRoutes: help.entries.flatMap((entry) =>
      entry.routes.filter((route) => !routes.includes(route)).map((route) => `${entry.id}: ${route}`),
    ),
    brokenAppLinks: [...help.appLinks].flatMap(([id, links]) =>
      links.filter((href) => !matchesRoute(href)).map((href) => `${id}: ${href}`),
    ),
    missingAnchors: [...help.articles].flatMap(([id, article]) =>
      (article.tour ?? []).filter((step) => !anchors.has(step.anchor)).map((step) => `${id}: ${step.anchor}`),
    ),
    missingArticles: [...new Set(cited)].filter((id) => !ids.has(id)),
  };
}
