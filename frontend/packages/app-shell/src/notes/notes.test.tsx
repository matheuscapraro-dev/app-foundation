import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { fakeApi, renderScreen, someone } from "@foundation/app-shell/test/render";
import { NotesPanel } from "./notes-panel";
import type { NoteItem, NotesList } from "./types";

const TARGET = "tasks/task/42";
const BIA = { id: "33333333-3333-3333-3333-333333333333", name: "Bia Lima" };
const ANA = { id: someone.id, name: someone.name };

const note = (patch: Partial<NoteItem> = {}): NoteItem => ({
  id: "n1",
  target: TARGET,
  body: `Medida conferida, <@${BIA.id}> fecha o pedido?`,
  pinned: false,
  author: ANA,
  createdAt: new Date().toISOString(),
  editedAt: null,
  mentioned: [BIA],
  files: [],
  receipts: null,
  mentionsYouUnread: false,
  canEdit: true,
  ...patch,
});

const list = (items: NoteItem[], canWrite = true): NotesList => ({ items, canWrite });

const policy = { purpose: "note.attachment", maxBytes: 1024, accept: [".pdf"], acceptedLabels: "PDF" };

describe("notas de um registro", () => {
  it("mostra a menção com o nome de hoje e o recibo de quem escreveu", async () => {
    fakeApi({
      "GET /api/v1/notes": list([
        note({
          receipts: [
            {
              userId: BIA.id,
              status: "Read",
              notifiedAt: new Date().toISOString(),
              seenAt: new Date().toISOString(),
              readAt: new Date().toISOString(),
              emailedAt: null,
            },
          ],
        }),
      ]),
      "GET /api/v1/notes/mentionable": [ANA, { ...BIA, email: "bia@exemplo.test" }],
      "GET /api/v1/notes/uploads/policy": policy,
    });

    renderScreen(<NotesPanel target={TARGET} />, { me: someone });

    expect(await screen.findByText("@Bia Lima")).toBeInTheDocument();
    expect(await screen.findByText("Bia Lima leu")).toBeInTheDocument();
  });

  it("escreve a nota no alvo e limpa o campo", async () => {
    const calls = fakeApi({
      "GET /api/v1/notes": list([]),
      "GET /api/v1/notes/mentionable": [ANA],
      "GET /api/v1/notes/uploads/policy": policy,
      "POST /api/v1/notes": () => ({ body: note({ body: "Piso trocado", mentioned: [] }) }),
    });
    const user = userEvent.setup();

    renderScreen(<NotesPanel target={TARGET} />, { me: someone });
    expect(await screen.findByText(/Nenhuma nota aqui ainda/)).toBeInTheDocument();
    const field = screen.getByLabelText("Nota");
    await user.type(field, "Piso trocado");
    await user.click(screen.getByRole("button", { name: "Salvar nota" }));

    await waitFor(() =>
      expect(calls.find((call) => call.route === "POST /api/v1/notes")?.body).toEqual({
        target: TARGET,
        body: "Piso trocado",
        fileIds: [],
      }),
    );
    await waitFor(() => expect(field).toHaveValue(""));
  });

  it("lê a menção de quem abre o registro e esconde o campo de quem só lê", async () => {
    const calls = fakeApi({
      "GET /api/v1/notes": list(
        [
          note({
            author: BIA,
            body: `<@${ANA.id}> olha isso`,
            mentioned: [ANA],
            canEdit: false,
            mentionsYouUnread: true,
          }),
        ],
        false,
      ),
      "POST /api/v1/notes/read": () => ({}),
    });

    renderScreen(<NotesPanel target={TARGET} />, { me: someone });

    expect(await screen.findByText("olha isso", { exact: false })).toBeInTheDocument();
    expect(screen.queryByRole("form", { name: "Escrever nota" })).not.toBeInTheDocument();
    await waitFor(() =>
      expect(calls.find((call) => call.route === "POST /api/v1/notes/read")?.body).toEqual({
        target: TARGET,
      }),
    );
  });

  it("usa as rotas de outro app quando as notas vêm de lá, sem anexar arquivo novo", async () => {
    const API = "/api/v1/quote-notes";
    const QUOTE = "quotes/quote/7";
    const calls = fakeApi({
      [`GET ${API}`]: list([note({ target: QUOTE, files: [] })]),
      [`GET ${API}/mentionable`]: [ANA, BIA],
      [`POST ${API}`]: () => ({
        body: note({ target: QUOTE, body: "Vou ver com o cliente", mentioned: [] }),
      }),
    });
    const user = userEvent.setup();

    renderScreen(<NotesPanel target={QUOTE} source={{ api: API, uploads: false }} />, { me: someone });

    expect(await screen.findByText("@Bia Lima")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Anexar" })).not.toBeInTheDocument();
    await user.type(screen.getByLabelText("Nota"), "Vou ver com o cliente");
    await user.click(screen.getByRole("button", { name: "Salvar nota" }));

    await waitFor(() =>
      expect(calls.find((call) => call.route === `POST ${API}`)?.body).toEqual({
        target: QUOTE,
        body: "Vou ver com o cliente",
        fileIds: [],
      }),
    );
    expect(calls.some((call) => call.route.startsWith("GET /api/v1/notes"))).toBe(false);
  });
});
