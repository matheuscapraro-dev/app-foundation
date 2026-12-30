import { CalendarIcon, XIcon } from "lucide-react";
import { Suspense, useId, useState } from "react";
import { Button } from "@foundation/ui/components/button";
import { Popover, PopoverContent, PopoverTrigger } from "@foundation/ui/components/popover";
import { CalendarFallback, LazyCalendar, TypedDateInput } from "@foundation/ui/composed/date-picker-parts";
import { calendarBounds, formatIsoDate } from "@foundation/ui/lib/date-display";
import type { DatePreset } from "@foundation/ui/lib/date-presets";
import { fieldTriggerVariants, type FieldTriggerSize } from "@foundation/ui/lib/field-trigger";
import { isoDaysFromToday, parseIsoDate, toIsoDate } from "@foundation/ui/lib/iso-date";
import { cn } from "@foundation/ui/lib/utils";

export type { DatePreset } from "@foundation/ui/lib/date-presets";

export type DatePickerProps = {
  /** A data escolhida, "2026-10-15"; vazio quando não há. */
  value: string | undefined | null;
  onChange: (value: string | undefined) => void;
  /** O texto do gatilho enquanto não há data. */
  placeholder?: string;
  /** Mostra o botão de apagar a data. */
  clearable?: boolean;
  /** Atalhos ao lado do calendário, para as datas mais comuns (ver `lib/date-presets`). */
  presets?: DatePreset[];
  /** Limites aceitos, "2026-10-15" (inclusive). */
  min?: string;
  max?: string;
  size?: FieldTriggerSize;
  disabled?: boolean;
  /** Abre já com o calendário à mostra (edição no lugar). */
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean) => void;
  className?: string;
  id?: string;
  name?: string;
  "aria-label"?: string;
  "aria-invalid"?: true | undefined;
  "aria-describedby"?: string;
};

/**
 * Escolha de um dia: um gatilho com a cara dos campos, com a data por extenso, que abre o calendário
 * num balão. Dá para clicar no dia, escolher mês e ano no cabeçalho, usar um atalho ou digitar a
 * data ("15/10/2026", "amanhã"). Teclado e leitor de tela vêm do calendário (setas trocam o dia,
 * PageUp/PageDown o mês); escolher fecha o balão e devolve o foco ao gatilho.
 */
export function DatePicker({
  value,
  onChange,
  placeholder = "Escolha uma data",
  clearable = false,
  presets,
  min,
  max,
  size = "default",
  disabled,
  defaultOpen = false,
  onOpenChange,
  className,
  ...triggerProps
}: DatePickerProps) {
  const typedId = useId();
  const [open, setOpen] = useState(defaultOpen);
  const selected = parseIsoDate(value);
  const [month, setMonth] = useState<Date>(() => selected ?? new Date());
  const label = triggerProps["aria-label"];
  const today = isoDaysFromToday(0);
  const bounds = calendarBounds(min, max);

  const outOfRange = (iso: string) => (min !== undefined && iso < min) || (max !== undefined && iso > max);

  const changeOpen = (next: boolean) => {
    // Abre sempre no mês da data escolhida (ou no de hoje, ou no primeiro permitido).
    if (next)
      setMonth(selected ?? (outOfRange(today) ? (parseIsoDate(min) ?? parseIsoDate(max)!) : new Date()));
    setOpen(next);
    onOpenChange?.(next);
  };

  const pick = (next: string | undefined) => {
    onChange(next);
    changeOpen(false);
  };

  const text = formatIsoDate(value);

  return (
    <div className={cn("relative min-w-0", className)}>
      <Popover open={open} onOpenChange={changeOpen}>
        <PopoverTrigger
          disabled={disabled}
          render={
            <button
              type="button"
              {...triggerProps}
              aria-label={label ? `${label}: ${text || "sem data"}` : undefined}
              data-placeholder={text ? undefined : ""}
              className={cn(fieldTriggerVariants({ size }), "justify-start", clearable && text && "pr-9")}
            />
          }
        >
          <CalendarIcon aria-hidden="true" className="text-muted-foreground" />
          <span className="min-w-0 flex-1 truncate">{text || placeholder}</span>
        </PopoverTrigger>
        <PopoverContent align="start" className="w-auto gap-0 p-0" initialFocus={false}>
          <div className="flex flex-col sm:flex-row">
            {presets?.length ? (
              // Atalhos em grade em cima no celular; em coluna ao lado do calendário no monitor.
              <div className="grid grid-cols-2 content-start gap-1 border-b p-2 sm:flex sm:w-36 sm:flex-col sm:border-r sm:border-b-0">
                {presets.map((preset) => (
                  <Button
                    key={preset.label}
                    type="button"
                    size="xs"
                    variant={preset.value === value ? "secondary" : "ghost"}
                    className="justify-start"
                    disabled={outOfRange(preset.value)}
                    onClick={() => pick(preset.value)}
                  >
                    {preset.label}
                  </Button>
                ))}
              </div>
            ) : null}
            <div className="flex flex-col">
              <div className="border-b p-2">
                <TypedDateInput
                  id={typedId}
                  aria-label={label ? `Digitar ${label.toLowerCase()}` : "Digitar a data"}
                  value={value ?? undefined}
                  min={min}
                  max={max}
                  onPreview={(iso) => setMonth(parseIsoDate(iso)!)}
                  onCommit={pick}
                />
              </div>
              <Suspense fallback={<CalendarFallback />}>
                <LazyCalendar
                  mode="single"
                  autoFocus
                  captionLayout="dropdown"
                  {...bounds}
                  month={month}
                  onMonthChange={setMonth}
                  selected={selected}
                  disabled={[
                    ...(min ? [{ before: parseIsoDate(min)! }] : []),
                    ...(max ? [{ after: parseIsoDate(max)! }] : []),
                  ]}
                  onSelect={(date) => (date ? pick(toIsoDate(date)) : changeOpen(false))}
                />
              </Suspense>
              <div className="flex items-center justify-between gap-2 border-t p-2">
                {/* Um atalho "Hoje" já faz o papel do botão. */}
                {presets?.some((preset) => preset.value === today) ? (
                  <span />
                ) : (
                  <Button
                    type="button"
                    size="xs"
                    variant="ghost"
                    disabled={outOfRange(today)}
                    onClick={() => pick(today)}
                  >
                    Hoje
                  </Button>
                )}
                {clearable && selected ? (
                  <Button type="button" size="xs" variant="ghost" onClick={() => pick(undefined)}>
                    Limpar
                  </Button>
                ) : null}
              </div>
            </div>
          </div>
        </PopoverContent>
      </Popover>
      {clearable && selected && !disabled ? (
        <Button
          type="button"
          variant="ghost"
          size="icon-xs"
          aria-label={label ? `Limpar ${label.toLowerCase()}` : "Limpar data"}
          className="absolute top-1/2 right-1 -translate-y-1/2 text-muted-foreground"
          onClick={() => onChange(undefined)}
        >
          <XIcon />
        </Button>
      ) : null}
    </div>
  );
}
