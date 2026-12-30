import { describe, expect, it } from "vitest";
import {
  entriesForRoute,
  glossary,
  hasUnseenNews,
  news,
  normalizeText,
  searchHelp,
  visibleEntries,
  type HelpEntry,
} from "@foundation/app-shell/help/model";

const entry = (partial: Partial<HelpEntry> & Pick<HelpEntry, "id" | "title">): HelpEntry => ({
  kind: partial.id.split("/")[0] as HelpEntry["kind"],
  summary: "",
  routes: [],
  keywords: [],
  ...partial,
});

const ENTRIES = [
  entry({ id: "screens/deals", title: "Oportunidades", routes: ["/deals"], summary: "O funil de vendas." }),
  entry({
    id: "tasks/merge-contacts",
    title: "Juntar contatos repetidos",
    routes: ["/contacts"],
    keywords: ["duplicado"],
  }),
  entry({ id: "tasks/move-deal", title: "Mudar a etapa", routes: ["/deals"], summary: "Arraste no funil." }),
  entry({ id: "tasks/invite-team", title: "Convidar a equipe", permission: "users:manage" }),
  entry({ id: "terms/stage", title: "Etapa", summary: "Em que ponto a oportunidade está." }),
  entry({ id: "terms/client-pending", title: "Pendência do cliente", summary: "Esperando o cliente." }),
  entry({ id: "news/2026-10-01-a", title: "Antiga", date: "2026-10-01" }),
  entry({ id: "news/2026-10-22-b", title: "Nova", date: "2026-10-22" }),
];

describe("ajuda", () => {
  it("busca sem acento, por começo de palavra, com o título pesando mais", () => {
    expect(normalizeText("Pendência")).toBe("pendencia");
    expect(searchHelp(ENTRIES, "pendencia").map((found) => found.id)).toEqual(["terms/client-pending"]);
    expect(searchHelp(ENTRIES, "dupl").map((found) => found.id)).toEqual(["tasks/merge-contacts"]);
    expect(searchHelp(ENTRIES, "funil").map((found) => found.id)).toEqual([
      "tasks/move-deal",
      "screens/deals",
    ]);
    expect(searchHelp(ENTRIES, "etapa").map((found) => found.id)).toEqual(["terms/stage", "tasks/move-deal"]);
    expect(searchHelp(ENTRIES, "etapa cliente")).toEqual([]);
    expect(searchHelp(ENTRIES, "  ")).toEqual([]);
  });

  it("escolhe a tela e as tarefas da rota", () => {
    const here = entriesForRoute(ENTRIES, "/deals");
    expect(here.screen?.id).toBe("screens/deals");
    expect(here.tasks.map((found) => found.id)).toEqual(["tasks/move-deal"]);
  });

  it("esconde o que a pessoa não pode fazer", () => {
    expect(visibleEntries(ENTRIES, []).some((found) => found.id === "tasks/invite-team")).toBe(false);
    expect(visibleEntries(ENTRIES, ["users:manage"]).some((found) => found.id === "tasks/invite-team")).toBe(
      true,
    );
  });

  it("ordena o glossário e as novidades, e sabe se há novidade não vista", () => {
    expect(glossary(ENTRIES).map((found) => found.title)).toEqual(["Etapa", "Pendência do cliente"]);
    expect(news(ENTRIES).map((found) => found.title)).toEqual(["Nova", "Antiga"]);
    expect(hasUnseenNews(ENTRIES, null)).toBe(true);
    expect(hasUnseenNews(ENTRIES, "2026-10-01")).toBe(true);
    expect(hasUnseenNews(ENTRIES, "2026-10-22")).toBe(false);
  });
});
