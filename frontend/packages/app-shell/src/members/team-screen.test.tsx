import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { fakeApi, renderScreen, someone } from "@foundation/app-shell/test/render";
import { TeamScreen } from "./team-screen";

const members = [
  {
    userId: someone.id,
    name: "Ana Dona",
    email: "ana@exemplo.test",
    role: "Owner",
    joinedAt: "2026-10-01T12:00:00Z",
    isYou: true,
  },
  {
    userId: "33333333-3333-3333-3333-333333333333",
    name: "Bia",
    email: "bia@exemplo.test",
    role: "Agent",
    joinedAt: "2026-10-02T12:00:00Z",
    isYou: false,
  },
];

describe("equipe", () => {
  it("lista quem está e deixa o dono mudar o papel de outra pessoa", async () => {
    const calls = fakeApi({
      "GET /api/v1/members": members,
      "GET /api/v1/invitations": [],
      "PATCH /api/v1/members/33333333-3333-3333-3333-333333333333": { ...members[1], role: "Manager" },
    });

    renderScreen(<TeamScreen />, { me: someone });

    const bia = (await screen.findByText("Bia")).closest("li")!;
    // A própria pessoa não se edita: o papel dela aparece como selo.
    expect(within(screen.getByText("Ana Dona").closest("li")!).getByText("Dono")).toBeInTheDocument();

    await userEvent.click(within(bia).getByRole("combobox", { name: "Papel de Bia" }));
    await userEvent.click(await screen.findByRole("option", { name: "Gestor" }));

    await waitFor(() =>
      expect(calls).toContainEqual({
        route: "PATCH /api/v1/members/33333333-3333-3333-3333-333333333333",
        body: { role: "Manager" },
      }),
    );
  });

  it("sem e-mail confirmado, convidar fica desligado", async () => {
    fakeApi({ "GET /api/v1/members": members, "GET /api/v1/invitations": [] });

    renderScreen(<TeamScreen />, { me: { ...someone, emailVerified: false } });

    expect(await screen.findByRole("button", { name: "Convidar" })).toHaveAttribute("aria-disabled", "true");
  });
});
