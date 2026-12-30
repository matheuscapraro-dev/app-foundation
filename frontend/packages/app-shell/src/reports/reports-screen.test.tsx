import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { expect, it } from "vitest";
import { renderScreen } from "@foundation/app-shell/test/render";
import { MetricTile } from "./metric-tile";
import { compare, formatNumber } from "./numbers";
import { ReportTabs } from "./report-tabs";
import { ReportToolbar } from "./report-toolbar";
import type { ReportSearch } from "./search";

type Search = ReportSearch & { status?: string };
const query = { data: 12, isPending: false, isError: false } as never;

function Example() {
  const [search, setSearch] = useState<Search>({ status: "Sent" });
  const [tab, setTab] = useState<"a" | "b">("a");
  const change = (patch: Partial<Search>) => setSearch((prev) => ({ ...prev, ...patch }));
  return (
    <ReportTabs
      value={tab}
      onValueChange={setTab}
      compare={search.compare}
      tabs={[
        {
          value: "a",
          label: "Resultados",
          panel: () => (
            <MetricTile<number>
              icon={null}
              label="Cotações"
              query={query}
              value={formatNumber}
              comparison={(current) => compare({ current, previous: 10 })}
            />
          ),
        },
        { value: "b", label: "Perdas", panel: () => <p>Por que perdemos</p> },
      ]}
      toolbar={
        <ReportToolbar
          search={search}
          onChange={change}
          chips={search.status ? [{ key: "status", label: "Enviadas", clear: { status: undefined } }] : []}
          onClear={() => change({ status: undefined })}
        />
      }
    />
  );
}

it("anda pelos períodos, tira o filtro e escreve com o que compara", async () => {
  const user = userEvent.setup();
  renderScreen(<Example />);

  expect(await screen.findByText("+20% que no período anterior")).toBeInTheDocument();
  // Os últimos 30 dias vão até hoje: não há período seguinte, só o anterior.
  expect(screen.getByRole("button", { name: "Período seguinte" })).toBeDisabled();
  await user.click(screen.getByRole("button", { name: "Período anterior" }));
  expect(screen.getByRole("button", { name: "Período seguinte" })).toBeEnabled();

  await user.click(screen.getByRole("button", { name: "Tirar o filtro Enviadas" }));
  expect(screen.queryByRole("list", { name: "Filtros ligados" })).not.toBeInTheDocument();

  await user.click(screen.getByRole("combobox", { name: "Comparar com" }));
  await user.click(await screen.findByRole("option", { name: "vs. ano passado" }));
  expect(screen.getByText("+20% que no mesmo período do ano passado")).toBeInTheDocument();

  await user.click(screen.getByRole("tab", { name: "Perdas" }));
  expect(screen.getByText("Por que perdemos")).toBeInTheDocument();
});
