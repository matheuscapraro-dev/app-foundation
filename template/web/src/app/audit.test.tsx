import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { exampleAuditEntry } from "@foundation/testing/audit";
import { AGENT } from "@/test/data";
import { findScreenTitle, renderApp } from "@/test/render";
import { backend } from "@/test/server";

describe("auditoria", () => {
  it("a tela geral mostra tudo, nas palavras do app, e busca pelo nome do registro", async () => {
    backend.auditEntries = [
      exampleAuditEntry({
        entityType: "membership",
        entityId: "m1",
        entityLabel: "Bia Lima",
        changes: [{ field: "Role", before: "Agent", after: "Manager", masked: false, truncated: false }],
      }),
      exampleAuditEntry({ id: "2", batchId: "2", entityType: "label", entityLabel: "Urgente" }),
    ];
    const app = renderApp("/settings/audit");
    await findScreenTitle("Auditoria");

    expect(await screen.findByText("· Bia Lima")).toBeInTheDocument();
    expect(screen.getByText("Gestor")).toBeInTheDocument();
    await app.user.type(screen.getByRole("searchbox", { name: "Buscar na auditoria" }), "Urgente");
    await waitFor(() => expect(screen.queryByText("· Bia Lima")).not.toBeInTheDocument());
    expect(await screen.findByText("· Urgente")).toBeInTheDocument();
  });

  it("quem não tem a permissão não vê o item no menu", async () => {
    backend.me = AGENT;
    renderApp("/settings");
    expect(await screen.findByRole("link", { name: "Aparência" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Auditoria" })).not.toBeInTheDocument();
  });
});
