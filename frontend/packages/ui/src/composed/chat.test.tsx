import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { ChatBubble, ChatDayDivider, ChatLog } from "./chat";

describe("Chat", () => {
  it("é um registro que o leitor de tela acompanha, com o dia e as bolhas de cada lado", () => {
    render(
      <ChatLog label="Mensagens com Maria">
        <ChatDayDivider>Hoje</ChatDayDivider>
        <ChatBubble side="start" meta="10:00">
          Oi, quanto custa?
        </ChatBubble>
        <ChatBubble side="end" author="Ana" quote="Oi, quanto custa?" meta="10:01 · lida" badge="👍">
          R$ 100
        </ChatBubble>
      </ChatLog>,
    );

    const log = screen.getByRole("log", { name: "Mensagens com Maria" });
    expect(log).toHaveAttribute("aria-live", "polite");

    const [day, question, answer] = within(log).getAllByRole("listitem");
    expect(day).toHaveTextContent("Hoje");
    expect(question).toHaveAttribute("data-side", "start");
    expect(answer).toHaveAttribute("data-side", "end");
    expect(answer).toHaveTextContent("Ana");
    expect(answer).toHaveTextContent("10:01 · lida");
    expect(answer).toHaveTextContent("👍");
  });
});
