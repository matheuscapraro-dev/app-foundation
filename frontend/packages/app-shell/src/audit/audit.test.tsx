import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { fakeApi, renderScreen, someone } from "@foundation/app-shell/test/render";
import { AuditButton } from "./audit-button";
import { AuditLog } from "./audit-log";
import { AuditOperationRow } from "./audit-operation";
import { actorLabel, actorNote, changeView, detailViews, factViews, formatValue, groupByDay } from "./model";
import {
  auditTabs,
  groupOperations,
  initials,
  operationSummary,
  partsSummary,
  recordSummary,
} from "./operations";
import type { AuditDictionary, AuditEntry, AuditSlice, AuditSummary } from "./types";

const entry = (over: Partial<AuditEntry>): AuditEntry => ({
  id: "e1",
  occurredAt: "2026-12-20T15:00:00Z",
  batchId: "b1",
  operation: "Updated",
  action: null,
  entityType: "deal",
  entityId: "d1",
  rootType: "deal",
  rootId: "d1",
  changes: [],
  details: null,
  reason: null,
  actor: { kind: "person", id: "u1", name: "Bia Vendas", origin: null },
  ...over,
});

const dictionary: AuditDictionary = {
  entities: { deal: "Oportunidade", "deal-document": "Arquivo" },
  fields: { "deal.value": "Valor", ownerId: "Responsável" },
  actions: { "deal.exported": "exportou" },
  value: (field, value) =>
    field === "ownerId" ? { u1: "Bia Vendas", u2: "Caio Vendas" }[String(value)] : undefined,
};

const slice = (items: AuditEntry[], next: string | null = null): AuditSlice => ({ items, next });

const summary = (items: AuditEntry[]): AuditSummary => {
  const types = new Map<string, number>();
  const actors = new Map<string, { actor: AuditEntry["actor"]; count: number }>();
  for (const item of items) {
    types.set(item.entityType, (types.get(item.entityType) ?? 0) + 1);
    const key = item.actor.id ?? item.actor.kind;
    actors.set(key, { actor: item.actor, count: (actors.get(key)?.count ?? 0) + 1 });
  }
  return {
    total: items.length,
    types: [...types].map(([entityType, count]) => ({ entityType, count })),
    actors: [...actors.values()],
    first: items.at(-1)?.occurredAt ?? null,
    last: items[0]?.occurredAt ?? null,
  };
};

/** A API de mentira da trilha: as fatias e o resumo das mesmas linhas. */
const trailApi = (items: AuditEntry[]) =>
  fakeApi({ "GET /api/v1/audit/trail": slice(items), "GET /api/v1/audit/summary": summary(items) });

const addresses = (route: string) =>
  vi
    .mocked(globalThis.fetch)
    .mock.calls.map((call) => String(call[0]))
    .filter((address) => address.includes(route));

const auditor = { ...someone, permissions: ["audit:read"] };

describe("o que uma ação guardou", () => {
  it("vira nome e valor da tela, sem id nem vazio", () => {
    const line = entry({
      operation: "Action",
      action: "deal.exported",
      details: { value: 1200, rows: 12, fileId: "0199a000-0000-7000-8000-0000000000c1", note: null },
    });

    expect(detailViews(line, { ...dictionary, fields: { "deal.Value": "Valor", rows: "Linhas" } })).toEqual([
      { name: "Valor", text: "1.200" },
      { name: "Linhas", text: "12" },
    ]);
  });

  it("aparece junto do motivo", () => {
    render(
      <ul>
        <AuditOperationRow
          operation={
            groupOperations(
              [
                entry({
                  operation: "Action",
                  action: "deal.exported",
                  reason: "Pedido dela",
                  details: { rows: 12 },
                }),
              ],
              dictionary,
            )[0]!
          }
          recordType="deal"
          dictionary={{ ...dictionary, fields: { rows: "Linhas" } }}
          actions={undefined}
        />
      </ul>,
    );

    expect(screen.getByText("Motivo: Pedido dela")).toBeInTheDocument();
    expect(screen.getByText("Linhas").nextSibling).toHaveTextContent("12");
  });
});

describe("leitura da trilha de auditoria", () => {
  it("mostra o valor como a pessoa lê", () => {
    expect(formatValue(null)).toBe("—");
    expect(formatValue(true)).toBe("Sim");
    expect(formatValue(10000.5)).toBe("10.000,5");
    expect(formatValue("2026-12-20")).toBe("20/12/2026");
    expect(formatValue({ Name: "Flange", Quantity: 2, Note: null })).toBe("Name: Flange · Quantity: 2");
  });

  it("traduz campo e valor pelo dicionário do app, e deixa o nome técnico no que falta", () => {
    const owner = changeView(
      entry({}),
      { field: "ownerId", before: "u1", after: "u2", masked: false, truncated: false },
      dictionary,
    );
    expect(owner).toMatchObject({ label: "Responsável", before: "Bia Vendas", after: "Caio Vendas" });

    const unknown = changeView(
      entry({}),
      { field: "probability", before: null, after: 50, masked: false, truncated: false },
      dictionary,
    );
    expect(unknown).toMatchObject({ label: "probability", before: "—", after: "50" });
  });

  it("já sabe o nome do que vem dos pacotes, e o do app vence", () => {
    const pinned = { field: "Pinned", before: false, after: true, masked: false, truncated: false };
    const note = entry({ entityType: "note" });
    expect(changeView(note, pinned, {}).label).toBe("Fixada");
    expect(changeView(note, pinned, { fields: { Pinned: "No topo" } }).label).toBe("No topo");
  });

  it("resume o que foi feito com o registro pelos campos que mudaram", () => {
    const change = (field: string) => ({ field, before: 1, after: 2, masked: false, truncated: false });
    expect(recordSummary(entry({}), dictionary)).toBe("alterou");
    expect(recordSummary(entry({ changes: [change("value"), change("ownerId")] }), dictionary)).toBe(
      "alterou Valor e Responsável",
    );
    expect(
      recordSummary(entry({ changes: [change("value"), change("ownerId"), change("stage")] }), dictionary),
    ).toBe("alterou 3 campos");
    expect(recordSummary(entry({ operation: "Action", action: "deal.exported" }), dictionary)).toBe(
      "exportou",
    );
    expect(recordSummary(entry({ operation: "Restored" }), dictionary)).toBe("restaurou");
  });

  it("junta numa operação o que foi gravado junto, com o que pertence ao registro por tipo", () => {
    const file = (id: string, operation: AuditEntry["operation"], batchId = "b1") =>
      entry({ id, batchId, operation, entityType: "deal-document", entityId: id });
    const operations = groupOperations([
      file("f1", "Created"),
      entry({ id: "e1" }),
      file("f2", "Created"),
      file("f3", "Deleted", "b0"),
    ]);

    expect(operations.map((operation) => operation.id)).toEqual(["b1", "b0"]);
    expect(operations[0]!.records.map((item) => item.id)).toEqual(["e1"]);
    expect(operations[0]!.parts).toEqual([
      { type: "deal-document", entries: [file("f1", "Created"), file("f2", "Created")] },
    ]);
    // Sem linha do registro, a frase é a do que mudou nele.
    expect(operationSummary(operations[1]!, dictionary)).toBe("removeu arquivo");
    expect(
      operationSummary(groupOperations([file("f1", "Created"), file("f2", "Created")])[0]!, dictionary),
    ).toBe("adicionou 2 × arquivo");
    const plural = { ...dictionary, parts: [{ label: "Arquivos", types: ["deal-document"] }] };
    expect(
      partsSummary(groupOperations([file("f1", "Created"), file("f2", "Created")])[0]!.parts, plural),
    ).toBe("adicionou 2 arquivos");
  });

  it("separa o que a pessoa decidiu do que só acompanhou, na ordem das abas do app", () => {
    const change = (field: string) => ({ field, before: 1, after: 2, masked: false, truncated: false });
    const part = (id: string, entityType: string, ...fields: string[]) =>
      entry({ id, entityType, entityId: id, changes: fields.map(change) });
    const plan: AuditDictionary = {
      parts: [
        { label: "Etapas", types: ["step"] },
        { label: "Marcos", types: ["milestone"] },
      ],
      isConsequence: (field) => field === "Date",
    };
    const rows = [
      part("m1", "milestone", "Date"),
      part("m2", "milestone", "Label", "Date"),
      part("s1", "step", "Off"),
    ];

    const [operation] = groupOperations(rows, plan);
    expect(operation!.parts.map((item) => item.entries.map((row) => row.id))).toEqual([["s1"], ["m2"]]);
    expect(operation!.consequences.map((item) => item.entries.map((row) => row.id))).toEqual([["m1"]]);

    // Nada foi decidido (o sistema refez as datas): a consequência é o assunto e fica à vista.
    const [refresh] = groupOperations([rows[0]!], plan);
    expect(refresh!.parts).toHaveLength(1);
    expect(refresh!.consequences).toEqual([]);
  });

  it("monta as abas do registro pelo resumo, só as que têm linha", () => {
    const types = [
      { entityType: "deal", count: 4 },
      { entityType: "deal-document", count: 2 },
      { entityType: "note", count: 1 },
    ];
    expect(auditTabs(types, "deal", dictionary).map((tab) => [tab.label, tab.count])).toEqual([
      ["Tudo", 7],
      ["Dados", 4],
      ["Arquivo", 2],
      ["Nota", 1],
    ]);
    // O app pode juntar tipos numa aba só.
    const grouped = { ...dictionary, parts: [{ label: "Anexos e notas", types: ["deal-document", "note"] }] };
    expect(auditTabs(types, "deal", grouped).map((tab) => [tab.label, tab.count])).toEqual([
      ["Tudo", 7],
      ["Dados", 4],
      ["Anexos e notas", 3],
    ]);
    expect(auditTabs([], "deal", dictionary).map((tab) => tab.label)).toEqual(["Tudo"]);
  });

  it("tira as iniciais do nome para o avatar", () => {
    expect(initials("Ana Souza")).toBe("AS");
    expect(initials("ana de souza lima")).toBe("AL");
    expect(initials("Bia")).toBe("B");
    expect(initials(null)).toBe("");
  });

  it("mostra o tipo de quem não é pessoa e não some com quem foi removido", () => {
    expect(actorLabel({ kind: "agent", id: null, name: "Assistente", origin: null })).toBe(
      "Assistente · Agente",
    );
    expect(actorLabel({ kind: "system", id: null, name: null, origin: null })).toBe("Sistema");
    expect(actorLabel({ kind: "person", id: "u9", name: null, origin: null })).toBe("Pessoa removida");
  });

  it("diz o agente ou o app que fez e a pessoa que pediu", () => {
    const agent = { kind: "agent", id: "u1", name: "Ana Souza", origin: "Assistente" };
    const quotes = { kind: "integration", id: null, name: null, origin: "sample" };
    const origins = { origins: { sample: "Cotações" } };

    expect(actorLabel(agent)).toBe("Assistente, a pedido de Ana Souza");
    expect(actorNote(agent)).toBe("Agente");
    expect(actorLabel(quotes)).toBe("Exemplo");
    expect(actorLabel(quotes, origins)).toBe("Cotações");
    expect(actorLabel({ ...quotes, id: "u1", name: "Ana Souza" }, origins)).toBe(
      "Cotações, a pedido de Ana Souza",
    );
    // A consequência automática do que alguém fez diz de quem foi a ação.
    expect(actorLabel({ kind: "system", id: "u1", name: "Ana Souza", origin: null })).toBe(
      "Automático, após ação de Ana Souza",
    );
    // Sem tradução, o nome técnico; e a origem de quem não age por alguém segue ao lado da hora.
    expect(actorLabel({ ...quotes, origin: "erp" })).toBe("erp");
    expect(actorNote({ kind: "import", id: null, name: null, origin: "bubble" })).toBe("bubble");
  });

  it("chama a rotina pelo nome dela, e não de sistema", () => {
    const routine = { kind: "automation", id: null, name: null, origin: "Limpeza de arquivos" };

    expect(actorLabel(routine)).toBe("Limpeza de arquivos");
    expect(actorNote(routine)).toBe("Automação");
    expect(actorLabel({ ...routine, origin: null })).toBe("Automação");
  });

  it("conta o tamanho e a assinatura do arquivo de um anexo", () => {
    const sha = "3fa2b1c4".padEnd(64, "0");
    const attachment = entry({
      entityType: "deal-attachment",
      entityFacts: [
        { entityType: "stored-file", field: "Size", value: 2_621_440 },
        { entityType: "stored-file", field: "Sha256", value: sha },
      ],
    });

    expect(factViews(attachment, dictionary)).toEqual([
      { field: "Size", text: "2,5 MB" },
      { field: "Sha256", text: "assinatura 3fa2b1c4", full: sha },
    ]);
    // O app que traduz o campo vence o formato padrão; sem dados, nada a mostrar.
    const own = { value: (field: string) => (field === "Size" ? "grande" : undefined) };
    expect(factViews(attachment, own)[0]).toEqual({ field: "Size", text: "grande" });
    expect(factViews(entry({}), dictionary)).toEqual([]);
  });

  it("agrupa por dia na ordem em que veio", () => {
    const groups = groupByDay([
      entry({ id: "a", occurredAt: "2026-12-20T15:00:00Z" }),
      entry({ id: "b", occurredAt: "2026-12-20T14:00:00Z" }),
      entry({ id: "c", occurredAt: "2026-12-18T14:00:00Z" }),
    ]);
    expect(groups.map((group) => group.items.map((item) => item.id))).toEqual([["a", "b"], ["c"]]);
  });
});

describe("botão de auditoria de um registro", () => {
  it("não aparece para quem não tem a permissão", async () => {
    fakeApi({});
    renderScreen(
      <>
        <AuditButton target={{ entityType: "deal", entityId: "d1" }} permission="audit:read" />
        <p>Resto da tela</p>
      </>,
      { me: someone },
    );
    expect(await screen.findByText("Resto da tela")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Auditoria" })).not.toBeInTheDocument();
  });

  const changed = entry({
    id: "e2",
    batchId: "b2",
    actor: { kind: "person", id: "u2", name: "Caio Vendas", origin: null },
    changes: [
      { field: "value", before: 10000, after: 11000, masked: false, truncated: false },
      { field: "apiToken", before: null, after: null, masked: true, truncated: false },
    ],
  });
  const attached = entry({
    id: "f1",
    batchId: "b2",
    operation: "Created",
    entityType: "deal-document",
    entityId: "f1",
    entityLabel: "proposta.pdf",
    actor: changed.actor,
  });
  const created = entry({
    id: "e1",
    operation: "Created",
    changes: [{ field: "value", before: null, after: 10000, masked: false, truncated: false }],
  });

  const openDrawer = async () => {
    const user = userEvent.setup();
    renderScreen(
      <AuditButton
        target={{ entityType: "deal", entityId: "d1" }}
        permission="audit:read"
        recordName="Venda de flanges"
        dictionary={dictionary}
      />,
      { me: auditor },
    );
    await user.click(await screen.findByRole("button", { name: "Auditoria" }));
    return user;
  };

  // A gaveta é baixada sob demanda: com a máquina carregada, passa do segundo de espera padrão.
  const operations = () => screen.findAllByRole("listitem", {}, { timeout: 5000 });

  it("abre a gaveta com uma operação por vez: quem fez, o antes e o depois, e o que mudou junto", async () => {
    trailApi([changed, attached, created]);
    await openDrawer();

    const rows = await operations();
    expect(rows).toHaveLength(2);
    expect(within(rows[0]!).getByText("Caio Vendas")).toBeInTheDocument();
    expect(within(rows[0]!).getByText("alterou Valor e apiToken")).toBeInTheDocument();
    expect(within(rows[0]!).getByText("10.000")).toBeInTheDocument();
    expect(within(rows[0]!).getByText("11.000")).toBeInTheDocument();
    expect(within(rows[0]!).getByText("alterado (valor protegido)")).toBeInTheDocument();
    // O arquivo anexado na mesma gravação vem dentro da operação, com o nome dele.
    expect(within(rows[0]!).getByText("E também adicionou arquivo")).toBeInTheDocument();
    expect(within(rows[0]!).getByText("proposta.pdf")).toBeInTheDocument();
    expect(within(rows[1]!).getByText("Bia Vendas")).toBeInTheDocument();
    expect(screen.getByText("Venda de flanges")).toBeInTheDocument();
    expect(screen.getByText(/2 autores/)).toBeInTheDocument();
    expect(addresses("/audit/trail")).toHaveLength(1);
  });

  it("separa em abas o que é do registro e o que pertence a ele, e busca só a aba pedida", async () => {
    trailApi([changed, attached, created]);
    const user = await openDrawer();

    const tabs = await screen.findAllByRole("tab", {}, { timeout: 5000 });
    expect(tabs.map((tab) => tab.textContent)).toEqual(["Tudo3", "Dados2", "Arquivo1"]);

    await user.click(screen.getByRole("tab", { name: /Arquivo/ }));
    await vi.waitFor(() => expect(addresses("/audit/trail").at(-1)).toContain("parts=deal-document"));
  });

  it("recolhe o que só mudou junto, e a pessoa abre se quiser", async () => {
    const change = (field: string, before: string, after: string) => ({
      field,
      before,
      after,
      masked: false,
      truncated: false,
    });
    trailApi([
      entry({
        changes: [change("stage", "Novo", "Ganho"), change("closedAt", "2026-12-01", "2026-12-20")],
      }),
      entry({
        id: "e2",
        entityType: "deal-document",
        entityId: "f1",
        entityLabel: "Proposta",
        changes: [change("dueOn", "2027-01-01", "2027-01-05")],
      }),
    ]);
    renderScreen(
      <AuditButton
        target={{ entityType: "deal", entityId: "d1" }}
        permission="audit:read"
        recordName="Flanges"
        dictionary={{ ...dictionary, isConsequence: (field) => field === "closedAt" || field === "dueOn" }}
      />,
      { me: auditor },
    );
    await userEvent.click(await screen.findByRole("button", { name: /Auditoria/ }));

    expect(await screen.findByText("Ganho")).toBeVisible();
    expect(screen.getByText("20/12/2026")).not.toBeVisible();
    expect(screen.getByText("05/01/2027")).not.toBeVisible();
    await userEvent.click(screen.getByText("E 1 campo que mudou junto"));
    expect(screen.getByText("20/12/2026")).toBeVisible();
    await userEvent.click(screen.getByText("Mudou junto: alterou arquivo"));
    expect(screen.getByText("05/01/2027")).toBeVisible();
  });

  it("explica quando ainda não há nada registrado, sem abas nem filtros", async () => {
    trailApi([]);
    await openDrawer();

    expect(await screen.findByText("Nenhuma mudança registrada", {}, { timeout: 5000 })).toBeInTheDocument();
    expect(screen.queryByRole("tab")).not.toBeInTheDocument();
  });

  it("busca as mais antigas só quando a pessoa pede, de onde a fatia parou", async () => {
    let asked = 0;
    fakeApi({
      "GET /api/v1/audit/summary": summary([changed, created]),
      "GET /api/v1/audit/trail": () => {
        asked += 1;
        return { body: asked === 1 ? slice([changed], "c1") : slice([created]) };
      },
    });
    const user = await openDrawer();

    expect(await operations()).toHaveLength(1);
    await user.click(screen.getByRole("button", { name: "Ver mais antigas" }));
    await vi.waitFor(() => expect(screen.getAllByRole("listitem")).toHaveLength(2));
    expect(screen.getByText("É tudo o que há.")).toBeInTheDocument();
    expect(addresses("/audit/trail").at(-1)).toContain("cursor=c1");
  });
});

describe("tela geral de auditoria", () => {
  const picture = ["title", "value", "stage", "ownerId", "source"].map((field) => ({
    field,
    before: field === "title" ? "Flanges 200" : "x",
    after: null,
    masked: false,
    truncated: false,
  }));
  const named: AuditDictionary = {
    ...dictionary,
    recordName: (line) => {
      const title = line.changes.find((change) => change.field === "title");
      return typeof title?.before === "string" ? title.before : undefined;
    },
  };

  it("mostra de que registro é cada linha, recolhe o retrato e oferece a ação do app", async () => {
    trailApi([entry({ id: "e9", operation: "Deleted", changes: picture })]);
    const user = userEvent.setup();
    const restored: string[] = [];
    renderScreen(
      <AuditLog
        dictionary={named}
        actions={(line) =>
          line.operation === "Deleted" ? (
            <button type="button" onClick={() => restored.push(line.entityId)}>
              Restaurar
            </button>
          ) : null
        }
      />,
      { me: auditor },
    );

    const row = await screen.findByRole("listitem");
    expect(within(row).getByText("excluiu")).toBeInTheDocument();
    expect(within(row).getByText("Oportunidade")).toBeInTheDocument();
    expect(within(row).getByText("· Flanges 200")).toBeInTheDocument();
    expect(within(row).getByText("Ver o que havia").closest("details")).not.toHaveAttribute("open");

    await user.click(within(row).getByRole("button", { name: "Restaurar" }));
    expect(restored).toEqual(["d1"]);
  });

  it("restaura pela rota da plataforma só a exclusão que o servidor diz que volta", async () => {
    const items = [
      entry({ id: "e9", batchId: "b9", operation: "Deleted", entityLabel: "Flanges 300", restorable: true }),
      entry({ id: "e8", batchId: "b8", operation: "Deleted", entityId: "d2", entityLabel: "Eixo" }),
    ];
    fakeApi({
      "GET /api/v1/audit/trail": slice(items),
      "GET /api/v1/audit/summary": summary(items),
      "POST /api/v1/audit/deal/d1/restore": () => ({ status: 204 }),
    });
    const user = userEvent.setup();
    renderScreen(<AuditLog dictionary={named} />, { me: auditor });

    // Um botão só: o outro registro não volta.
    const restore = await screen.findByRole("button", { name: "Restaurar" });
    const before = addresses("/audit/trail").length;
    await user.click(restore);

    // A trilha se atualiza com a restauração.
    await waitFor(() => expect(addresses("/audit/deal/d1/restore")).toHaveLength(1));
    await waitFor(() => expect(addresses("/audit/trail").length).toBeGreaterThan(before));
  });

  it("prefere o nome que a trilha guardou ao que o app deduz", async () => {
    trailApi([entry({ id: "e9", operation: "Deleted", changes: picture, entityLabel: "Flanges 300" })]);
    renderScreen(<AuditLog dictionary={named} />, { me: auditor });

    expect(await screen.findByText("· Flanges 300")).toBeInTheDocument();
  });

  it("filtra por operação, abre no filtro que o app pedir e busca pelo nome", async () => {
    trailApi([]);
    const last = () => addresses("/audit/trail").at(-1);
    const user = userEvent.setup();
    renderScreen(<AuditLog dictionary={dictionary} initialOperation="Deleted" />, { me: auditor });

    expect(await screen.findByText("Nenhuma exclusão registrada")).toBeInTheDocument();
    expect(last()).toContain("operation=Deleted");

    await user.click(screen.getByRole("button", { name: "Tudo" }));
    expect(await screen.findByText("Nenhuma mudança registrada")).toBeInTheDocument();
    expect(last()).not.toContain("operation=");

    await user.type(screen.getByRole("searchbox", { name: "Buscar na auditoria" }), "flange");
    await vi.waitFor(() => expect(last()).toContain("search=flange"));
    expect(await screen.findByText("Nada registrado com este filtro")).toBeInTheDocument();
  });

  it("oferece no filtro por pessoa só quem aparece na trilha", async () => {
    const caio = { kind: "person", id: "u2", name: "Caio Vendas", origin: null };
    trailApi([entry({ id: "a" }), entry({ id: "b", batchId: "b2", actor: caio })]);
    const user = userEvent.setup();
    renderScreen(<AuditLog dictionary={dictionary} />, { me: auditor });

    await user.click(await screen.findByRole("combobox", { name: "Quem fez" }));
    await user.click(await screen.findByRole("option", { name: "Caio Vendas (1)" }));
    await vi.waitFor(() => expect(addresses("/audit/trail").at(-1)).toContain("actorId=u2"));
  });

  it("numa lista, não mostra id de outro registro e traduz o item aberto pelo nome com a mesma coluna", () => {
    const id = "fce8020e-4a3d-4989-83a8-612ffa385340";
    const order = entry({
      entityType: "order",
      changes: [
        {
          field: "Lines",
          before: null,
          after: [{ description: "Eixo", price: 12.5, planId: id, orderIds: [id], notes: [] }],
          masked: false,
          truncated: false,
        },
        { field: "Lines.Eixo.Price", before: 12.5, after: 14, masked: false, truncated: false },
        {
          field: "Lines.Flange",
          before: null,
          after: { description: "Flange", price: 3, planId: id },
          masked: false,
          truncated: false,
        },
      ],
    });
    const names: AuditDictionary = {
      fields: { Lines: "Itens", Description: "Descrição", Price: "Preço" },
      value: (field, value) => (field === "Lines.Price" ? `R$ ${String(value)}` : undefined),
    };

    const [whole, price, added] = order.changes.map((change) => changeView(order, change, names));

    expect(whole!.list!.added).toEqual(["Descrição: Eixo · Preço: R$ 12.5"]);
    expect([price!.label, price!.before, price!.after]).toEqual(["Itens › Eixo › Preço", "R$ 12.5", "R$ 14"]);
    expect(added!.after).toBe("Descrição: Flange · Preço: R$ 3");
  });

  it("de uma lista, mostra só o que saiu e o que entrou, com as colunas pelo nome", () => {
    const table = entry({
      entityType: "price-table",
      changes: [
        {
          field: "Book.LaserCost",
          before: [
            { material: "Aço", thickness: 3, low: 1.2 },
            { material: "Inox", thickness: 3, low: 4 },
          ],
          after: [
            { material: "Inox", thickness: 3, low: 4 },
            { material: "Aço", thickness: 3, low: 1.5 },
            { material: "Latão", thickness: 2, low: 6 },
          ],
          masked: false,
          truncated: false,
        },
      ],
    });
    const names: AuditDictionary = {
      fields: { Book: "Tabela de custos", "Book.LaserCost": "Corte a laser", Material: "Material" },
    };

    const view = changeView(table, table.changes[0]!, names);

    expect(view.label).toBe("Corte a laser");
    expect(view.list).toEqual({
      removed: ["Material: Aço · thickness: 3 · low: 1,2"],
      added: ["Material: Aço · thickness: 3 · low: 1,5", "Material: Latão · thickness: 2 · low: 6"],
    });
  });

  it("dá nome ao campo de dentro de um valor composto pelo maior trecho traduzido", () => {
    const names: AuditDictionary = { fields: { "Book.OptionSets": "Parâmetros", Laser: "Laser" } };
    const change = { field: "Book.OptionSets.Laser.A", before: 1, after: 2, masked: false, truncated: false };

    expect(changeView(entry({ changes: [change] }), change, names).label).toBe("Parâmetros › Laser › A");
    expect(changeView(entry({ changes: [change] }), change, {}).label).toBe("Book › OptionSets › Laser › A");
  });

  it("mostra o nome que a pessoa reconhece no lugar do id, e o id só em segundo plano", () => {
    const silva = "01a2ade3-aedf-7615-9641-03c5400fc241";
    const orphan = "01a2ade3-aedf-7615-9641-03c5400fc299";
    const row = entry({ operation: "Updated" });
    const named = changeView(
      row,
      {
        field: "AccountId",
        before: orphan,
        after: silva,
        afterLabel: "Metalúrgica Silva",
        masked: false,
        truncated: false,
      },
      {},
    );
    expect(named.after).toBe("Metalúrgica Silva");
    expect(named.afterId).toBe(silva);
    // Sem nome conhecido, o id não vira o texto.
    expect(named.before).toBe("Registro sem nome");
    expect(named.long).toBe(false);

    const note = changeView(
      row,
      { field: "Body", before: "curta", after: "linha\n".repeat(8), masked: false, truncated: false },
      {},
    );
    expect(note.long).toBe(true);
  });
});
