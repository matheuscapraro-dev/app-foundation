import { fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "./tabs";

function Example() {
  const [value, setValue] = useState("overview");
  return (
    <Tabs value={value} onValueChange={setValue}>
      <TabsList aria-label="Partes da conta">
        <TabsTrigger value="overview">Visão geral</TabsTrigger>
        <TabsTrigger value="activity">Atividade</TabsTrigger>
        <TabsTrigger value="conversation">Conversa</TabsTrigger>
      </TabsList>
      <TabsContent value="overview">Números</TabsContent>
      <TabsContent value="activity">Linha do tempo</TabsContent>
      <TabsContent value="conversation">Chat</TabsContent>
    </Tabs>
  );
}

describe("Tabs", () => {
  it("mostra só o painel da aba escolhida, ligado a ela", () => {
    render(<Example />);

    const tab = screen.getByRole("tab", { name: "Visão geral" });
    expect(tab).toHaveAttribute("aria-selected", "true");
    expect(screen.getByRole("tabpanel", { name: "Visão geral" })).toHaveTextContent("Números");
    expect(screen.queryByText("Chat")).not.toBeInTheDocument();
  });

  it("as setas trocam de aba e levam o foco, dando a volta nas pontas", () => {
    render(<Example />);

    const first = screen.getByRole("tab", { name: "Visão geral" });
    first.focus();
    fireEvent.keyDown(first, { key: "ArrowLeft" });

    const last = screen.getByRole("tab", { name: "Conversa" });
    expect(last).toHaveFocus();
    expect(last).toHaveAttribute("aria-selected", "true");
    expect(screen.getByRole("tabpanel")).toHaveTextContent("Chat");
    // Só a escolhida entra na ordem do Tab; as outras, pelas setas.
    expect(first).toHaveAttribute("tabindex", "-1");
  });
});
