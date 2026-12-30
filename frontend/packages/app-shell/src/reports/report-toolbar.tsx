import { ChevronLeftIcon, ChevronRightIcon } from "lucide-react";
import type { ReactNode } from "react";
import { Button } from "@foundation/ui/components/button";
import { DateRangePicker } from "@foundation/ui/composed/date-range-picker";
import { SelectBox } from "@foundation/ui/composed/select-box";
import { ActiveFilters, type FilterChip } from "../views/active-filters";
import { datesOf, DEFAULT_PERIOD, PERIOD_LABELS, shiftPeriod } from "./period";
import { PERIOD_PRESETS, type PeriodPreset, type PeriodSearch, type ReportSearch } from "./search";

const PERIOD_OPTIONS = PERIOD_PRESETS.map((value) => ({ value, label: PERIOD_LABELS[value] }));
const COMPARE_OPTIONS = [
  { value: "previous", label: "vs. período anterior" },
  { value: "lastYear", label: "vs. ano passado" },
];

// Em tela estreita o período e a comparação dividem a primeira linha; na larga, cada um fica do seu tamanho.
const SELECT_WIDTH = "w-auto min-w-32 flex-auto @2xl/page:min-w-44 @2xl/page:flex-none";

type ReportToolbarProps<Search extends ReportSearch> = {
  search: Search;
  onChange: (patch: Partial<Search>) => void;
  /** A aba olha para um período; a que mostra só o de agora esconde o período e a comparação. */
  hasPeriod?: boolean;
  /** O botão dos filtros do app (`FiltersButton`). */
  filters?: ReactNode;
  /** Os filtros ligados, em pílulas que se tiram com um clique. */
  chips?: readonly FilterChip<Partial<Search>>[];
  onClear?: () => void;
  /** O menu das visões salvas (`SavedViewsMenu`), no canto. */
  views?: ReactNode;
};

/**
 * A barra de um relatório, igual em todos os apps: o período (com as setas para o do lado) e a comparação à vista,
 * os filtros num painel e as visões salvas no canto.
 */
export function ReportToolbar<Search extends ReportSearch>({
  search,
  onChange,
  hasPeriod = true,
  filters,
  chips = [],
  onClear,
  views,
}: ReportToolbarProps<Search>) {
  const change = (patch: ReportSearch) => onChange(patch as Partial<Search>);
  const period = search.period ?? DEFAULT_PERIOD;
  const dates = datesOf(search);

  return (
    <div className="grid gap-2">
      <div className="flex flex-wrap items-center gap-2" role="group" aria-label="Filtros dos relatórios">
        {hasPeriod ? (
          <>
            <div className="flex flex-auto items-center gap-1 @2xl/page:flex-none">
              <PeriodStep label="Período anterior" to={shiftPeriod(search, -1)} onGo={change}>
                <ChevronLeftIcon />
              </PeriodStep>
              <SelectBox
                aria-label="Período"
                className={SELECT_WIDTH}
                options={PERIOD_OPTIONS}
                value={period}
                onValueChange={(next) => {
                  if (!next) return;
                  const preset = next as PeriodPreset;
                  // Ao entrar no personalizado, as datas começam nas do período que estava na tela.
                  change(
                    preset === "custom"
                      ? { period: preset, ...dates }
                      : {
                          period: preset === DEFAULT_PERIOD ? undefined : preset,
                          from: undefined,
                          to: undefined,
                        },
                  );
                }}
              />
              <PeriodStep label="Período seguinte" to={shiftPeriod(search, 1)} onGo={change}>
                <ChevronRightIcon />
              </PeriodStep>
            </div>
            {period === "custom" ? (
              <DateRangePicker
                aria-label="Período personalizado"
                value={dates}
                onChange={({ from, to }) => from && to && change({ from, to })}
              />
            ) : null}
            <SelectBox
              aria-label="Comparar com"
              className={SELECT_WIDTH}
              options={COMPARE_OPTIONS}
              value={search.compare ?? "previous"}
              onValueChange={(next) => change({ compare: next === "lastYear" ? next : undefined })}
            />
          </>
        ) : null}
        {filters}
        {views ? <div className="ml-auto">{views}</div> : null}
      </div>
      {chips.length > 0 && onClear ? (
        <ActiveFilters chips={chips} onChange={onChange} onClear={onClear} />
      ) : null}
    </div>
  );
}

/** Uma seta do período: vai para o do lado, do mesmo tamanho; desligada quando não há (o futuro). */
function PeriodStep({
  label,
  to,
  onGo,
  children,
}: {
  label: string;
  to: PeriodSearch | null;
  onGo: (patch: PeriodSearch) => void;
  children: ReactNode;
}) {
  return (
    <Button
      variant="outline"
      size="icon"
      aria-label={label}
      title={label}
      disabled={!to}
      onClick={() => to && onGo(to)}
    >
      {children}
    </Button>
  );
}
