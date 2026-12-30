import { CalendarRangeIcon, XIcon } from "lucide-react";
import { Suspense, useState } from "react";
import type { DateRange as DayPickerRange } from "react-day-picker";
import { Button } from "@foundation/ui/components/button";
import { Popover, PopoverContent, PopoverTrigger } from "@foundation/ui/components/popover";
import { CalendarFallback, LazyCalendar } from "@foundation/ui/composed/date-picker-parts";
import { useIsMobile } from "@foundation/ui/hooks/use-mobile";
import { calendarBounds, formatIsoRange } from "@foundation/ui/lib/date-display";
import type { DateRangePreset } from "@foundation/ui/lib/date-presets";
import { fieldTriggerVariants, type FieldTriggerSize } from "@foundation/ui/lib/field-trigger";
import { parseIsoDate, toIsoDate } from "@foundation/ui/lib/iso-date";
import { cn } from "@foundation/ui/lib/utils";

export type { DateRangePreset } from "@foundation/ui/lib/date-presets";

/** Um período em dias da API ("2026-10-15"); uma ponta vazia deixa o período aberto daquele lado. */
export type DateRangeValue = { from?: string; to?: string };

export type DateRangePickerProps = {
  value: DateRangeValue | undefined | null;
  onChange: (value: DateRangeValue) => void;
  /** O texto do gatilho enquanto não há período. */
  placeholder?: string;
  /** Mostra o botão de apagar o período. */
  clearable?: boolean;
  /** Atalhos ao lado do calendário ("Últimos 30 dias"; ver `lib/date-presets`). */
  presets?: DateRangePreset[];
  /** Limites aceitos, "2026-10-15" (inclusive). */
  min?: string;
  max?: string;
  size?: FieldTriggerSize;
  disabled?: boolean;
  onOpenChange?: (open: boolean) => void;
  className?: string;
  id?: string;
  "aria-label"?: string;
  "aria-invalid"?: true | undefined;
  "aria-describedby"?: string;
};

/**
 * Escolha de um período num gatilho só ("15 de out. – 22 de out. de 2026"): o primeiro clique marca
 * o começo, o segundo o fim, e o balão fecha. Dois meses lado a lado no monitor, um no celular.
 * Atalhos escolhem o período inteiro de uma vez.
 */
export function DateRangePicker({
  value,
  onChange,
  placeholder = "Escolha o período",
  clearable = false,
  presets,
  min,
  max,
  size = "default",
  disabled,
  onOpenChange,
  className,
  ...triggerProps
}: DateRangePickerProps) {
  const isMobile = useIsMobile();
  const [open, setOpen] = useState(false);
  // O período sendo marcado no balão: só vai para fora quando as duas pontas estão escolhidas.
  const [draft, setDraft] = useState<DayPickerRange | undefined>(undefined);
  const from = parseIsoDate(value?.from);
  const to = parseIsoDate(value?.to);
  const [month, setMonth] = useState<Date>(() => from ?? new Date());
  const label = triggerProps["aria-label"];
  const text = formatIsoRange(value?.from, value?.to);
  const hasValue = Boolean(from || to);
  const months = isMobile ? 1 : 2;

  const changeOpen = (next: boolean) => {
    if (next) {
      setDraft(from || to ? { from, to } : undefined);
      // Com dois meses, o fim fica no da direita.
      const anchor = from ?? to ?? new Date();
      setMonth(!from && to && months === 2 ? new Date(to.getFullYear(), to.getMonth() - 1, 1) : anchor);
    }
    setOpen(next);
    onOpenChange?.(next);
  };

  const commit = (next: DateRangeValue) => {
    onChange(next);
    changeOpen(false);
  };

  const isPreset = (preset: DateRangePreset) => preset.from === value?.from && preset.to === value?.to;
  const outOfRange = (preset: DateRangePreset) =>
    (min !== undefined && preset.from < min) || (max !== undefined && preset.to > max);

  return (
    <div className={cn("relative min-w-0", className)}>
      <Popover open={open} onOpenChange={changeOpen}>
        <PopoverTrigger
          disabled={disabled}
          render={
            <button
              type="button"
              {...triggerProps}
              aria-label={label ? `${label}: ${text || "sem período"}` : undefined}
              data-placeholder={text ? undefined : ""}
              className={cn(fieldTriggerVariants({ size }), "justify-start", clearable && hasValue && "pr-9")}
            />
          }
        >
          <CalendarRangeIcon aria-hidden="true" className="text-muted-foreground" />
          <span className="min-w-0 flex-1 truncate">{text || placeholder}</span>
        </PopoverTrigger>
        <PopoverContent align="start" className="w-auto gap-0 p-0" initialFocus={false}>
          <div className="flex flex-col sm:flex-row">
            {presets?.length ? (
              <div className="grid grid-cols-2 content-start gap-1 border-b p-2 sm:flex sm:w-40 sm:flex-col sm:border-r sm:border-b-0">
                {presets.map((preset) => (
                  <Button
                    key={preset.label}
                    type="button"
                    size="xs"
                    variant={isPreset(preset) ? "secondary" : "ghost"}
                    className="justify-start"
                    disabled={outOfRange(preset)}
                    onClick={() => commit({ from: preset.from, to: preset.to })}
                  >
                    {preset.label}
                  </Button>
                ))}
              </div>
            ) : null}
            <div className="flex flex-col">
              <Suspense fallback={<CalendarFallback months={months} />}>
                <LazyCalendar
                  mode="range"
                  autoFocus
                  captionLayout={months === 1 ? "dropdown" : "label"}
                  numberOfMonths={months}
                  // Com dois meses lado a lado, o dia do mês vizinho apareceria marcado duas vezes.
                  showOutsideDays={months === 1}
                  {...calendarBounds(min, max)}
                  month={month}
                  onMonthChange={setMonth}
                  selected={draft}
                  disabled={[
                    ...(min ? [{ before: parseIsoDate(min)! }] : []),
                    ...(max ? [{ after: parseIsoDate(max)! }] : []),
                  ]}
                  onSelect={(_range, day) => {
                    // Dois cliques: o começo e o fim. Com um período já marcado, o clique começa
                    // outro em vez de esticar o atual; um fim antes do começo vira o novo começo.
                    const start = draft?.from;
                    if (!start || draft.to || day < start) return setDraft({ from: day, to: undefined });
                    commit({ from: toIsoDate(start), to: toIsoDate(day) });
                  }}
                />
              </Suspense>
              <div className="flex items-center justify-between gap-2 border-t p-2">
                <p className="text-xs text-muted-foreground" aria-live="polite">
                  {draft?.from && !draft.to ? "Agora escolha o último dia." : "Escolha o primeiro dia."}
                </p>
                {clearable && hasValue ? (
                  <Button type="button" size="xs" variant="ghost" onClick={() => commit({})}>
                    Limpar
                  </Button>
                ) : null}
              </div>
            </div>
          </div>
        </PopoverContent>
      </Popover>
      {clearable && hasValue && !disabled ? (
        <Button
          type="button"
          variant="ghost"
          size="icon-xs"
          aria-label={label ? `Limpar ${label.toLowerCase()}` : "Limpar período"}
          className="absolute top-1/2 right-1 -translate-y-1/2 text-muted-foreground"
          onClick={() => onChange({})}
        >
          <XIcon />
        </Button>
      ) : null}
    </div>
  );
}
