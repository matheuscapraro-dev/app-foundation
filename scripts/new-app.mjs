#!/usr/bin/env node
// Cria um app novo em apps/<id>, a partir de template/. O modelo é um app de verdade, com nome e portas
// de exemplo; aqui eles viram os do app novo, no conteúdo e no nome dos arquivos.
//
//   node scripts/new-app.mjs <id> --name NomeDoApp --description "O que ele faz." [--port 5400]
//
// --port é a primeira de quatro portas de desenvolvimento seguidas: front, API, prévia do build e Postgres.
// Sem ela, o gerador usa a primeira faixa livre entre os apps que já existem.
import {
  cpSync,
  existsSync,
  readdirSync,
  readFileSync,
  renameSync,
  rmSync,
  statSync,
  writeFileSync,
} from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { parseArgs } from "node:util";

const root = dirname(dirname(fileURLToPath(import.meta.url)));
const SAMPLE = {
  id: "templateapp",
  name: "TemplateApp",
  description: "Descrição do app de modelo.",
  ports: ["5390", "5391", "4390", "5439"],
};
const FIRST_PORT = 5400;
const PORTS_PER_APP = 10;

function fail(message) {
  console.error(`erro: ${message}`);
  process.exit(1);
}

const { values, positionals } = parseArgs({
  allowPositionals: true,
  options: { name: { type: "string" }, description: { type: "string" }, port: { type: "string" } },
});
const [id] = positionals;
if (!id || !/^[a-z][a-z0-9]{1,30}$/.test(id)) {
  fail(
    "diga o id do app: letras minúsculas e números, começando por letra (ex.: node scripts/new-app.mjs pedidos)",
  );
}
const name = values.name ?? id[0].toUpperCase() + id.slice(1);
if (!/^[A-Z][A-Za-z0-9]{1,40}$/.test(name))
  fail("--name vira namespace do C#: PascalCase, sem espaço nem acento");
if (name === "Foundation" || name === SAMPLE.name) fail(`--name não pode ser ${name}`);
const description = values.description ?? `O app ${name}.`;
if (/["\\\n<>&]/.test(description))
  fail('--description não aceita aspas, barra invertida, quebra de linha, "<", ">" nem "&"');

const target = join(root, "apps", id);
if (existsSync(target)) fail(`apps/${id} já existe`);

function usedPorts() {
  const apps = join(root, "apps");
  if (!existsSync(apps)) return new Set();
  return new Set(
    readdirSync(apps)
      .map((app) => join(apps, app, "api/src"))
      .filter((path) => existsSync(path))
      .flatMap((path) => readdirSync(path).map((project) => join(path, project, "appsettings.json")))
      .filter((path) => existsSync(path))
      .flatMap((path) =>
        [...readFileSync(path, "utf8").matchAll(/localhost:(\d{4,5})/g)].map((match) => Number(match[1])),
      ),
  );
}

function firstPort() {
  if (values.port !== undefined) {
    const port = Number(values.port);
    if (!Number.isInteger(port) || port < 1024 || port > 65000) fail("--port é um número entre 1024 e 65000");
    return port;
  }
  const used = usedPorts();
  let port = FIRST_PORT;
  while (used.has(port)) port += PORTS_PER_APP;
  return port;
}

const base = firstPort();
const replacements = [
  [SAMPLE.description, description],
  [SAMPLE.name, name],
  [SAMPLE.id.toUpperCase(), id.toUpperCase()],
  [SAMPLE.id, id],
  ...SAMPLE.ports.map((port, index) => [port, String(base + index)]),
];
// Uma passada só: o que uma troca escreveu nunca é trocado pela seguinte.
const pattern = new RegExp(
  replacements
    .map(([from]) => (/^\d+$/.test(from) ? `(?<!\\d)${from}(?!\\d)` : from.replace(/\./g, "\\.")))
    .join("|"),
  "g",
);
const lookup = new Map(replacements);
const render = (text) => text.replace(pattern, (match) => lookup.get(match));

const GENERATED = new Set(["node_modules", "bin", "obj", "dist", ".turbo", ".local", "TestResults"]);

function rewrite(directory) {
  for (const entry of readdirSync(directory)) {
    const path = join(directory, render(entry));
    if (path !== join(directory, entry)) renameSync(join(directory, entry), path);
    if (statSync(path).isDirectory()) rewrite(path);
    else {
      const bytes = readFileSync(path);
      if (!bytes.includes(0)) writeFileSync(path, render(bytes.toString("utf8")));
    }
  }
}

try {
  cpSync(join(root, "template"), target, {
    recursive: true,
    filter: (source) => !GENERATED.has(source.split(/[\\/]/).at(-1)),
  });
  rewrite(target);
} catch (error) {
  rmSync(target, { recursive: true, force: true });
  throw error;
}

console.log(`apps/${id} criado (front ${base}, API ${base + 1}, prévia ${base + 2}, Postgres ${base + 3}).

Próximos passos:
  pnpm install
  (cd apps/${id}/api && dotnet build)
  pnpm exec prettier --write apps/${id}
  scripts/check.sh app ${id}
  apps/${id}/README.md explica o login e como rodar.`);
