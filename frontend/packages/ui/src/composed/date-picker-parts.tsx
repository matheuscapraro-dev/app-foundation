// Peças comuns ao DatePicker e ao DateRangePicker: o calendário sob demanda, o campo de digitar a
// data e os limites do cabeçalho de mês e ano.
import { lazy, useState, type ComponentProps } from "react";
import { Input } from "@foundation/ui/components/input";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { formatTypedDate } from "@foundation/ui/lib/date-display";
import { parseTypedDate } from "@foundation/ui/lib/iso-date";
import { cn } from "@foundation/ui/lib/utils";

/** O calendário (react-day-picker e as datas em português) só é baixado quando alguém abre o seletor. */
export const LazyCalendar = lazy(() =>
  import("@foundation/ui/components/calendar").then((module) => ({ default: module.Calendar })),
);

export function CalendarFallback({ months = 1 }: { months?: number }) {
  return (
    <div className="flex gap-4 p-2">
      {Array.from({ length: months }, (_, index) => (
        <Skeleton key={index} className="h-72 w-60 pointer-coarse:h-84 pointer-coarse:w-74" />
      ))}
    </div>
  );
}

type TypedDateInputProps = Omit<ComponentProps<typeof Input>, "value" | "onChange"> & {
  /** O dia atual do campo, "2026-10-15"; o texto recomeça nele quando muda por fora. */
  value: string | undefined;
  /** Um dia válido e dentro dos limites, confirmado com Enter. */
  onCommit: (value: string) => void;
  /** Enquanto digita: o dia que o texto já forma, para o calendário ir até o mês dele. */
  onPreview?: (value: string) => void;
  min?: string;
  max?: string;
};

/**
 * Digitar a data em vez de clicar ("15/10/2026", "15/10", "amanhã"): Enter confirma. Texto que não
 * é data, ou fora dos limites, avisa embaixo e não muda nada.
 */
export function TypedDateInput({
  value,
  onCommit,
  onPreview,
  min,
  max,
  className,
  ...props
}: TypedDateInputProps) {
  const [text, setText] = useState(() => formatTypedDate(value));
  const [lastValue, setLastValue] = useState(value);
  const [error, setError] = useState<string | null>(null);

  // A data mudou por fora (calendário, atalho): o texto acompanha.
  if (value !== lastValue) {
    setLastValue(value);
    setText(formatTypedDate(value));
    setError(null);
  }

  const outOfRange = (iso: string) => (min !== undefined && iso < min) || (max !== undefined && iso > max);

  const commit = () => {
    if (!text.trim()) return;
    const parsed = parseTypedDate(text);
    if (!parsed) return setError("Use dia/mês/ano, como 15/10/2026.");
    if (outOfRange(parsed)) return setError("Essa data está fora do permitido.");
    setError(null);
    onCommit(parsed);
  };

  const errorId = props.id ? `${props.id}-error` : undefined;

  return (
    <div className={cn("grid gap-1", className)}>
      <Input
        {...props}
        inputMode="numeric"
        autoComplete="off"
        placeholder="dd/mm/aaaa"
        value={text}
        aria-invalid={error ? true : undefined}
        aria-describedby={error ? errorId : undefined}
        className="h-8 pointer-coarse:h-9"
        onChange={(event) => {
          const next = event.target.value;
          setText(next);
          setError(null);
          const parsed = parseTypedDate(next);
          if (parsed && !outOfRange(parsed)) onPreview?.(parsed);
        }}
        onKeyDown={(event) => {
          if (event.key !== "Enter") return;
          // Dentro de um formulário, Enter aqui escolhe a data em vez de enviar.
          event.preventDefault();
          commit();
        }}
      />
      {error ? (
        <p id={errorId} role="alert" className="text-xs text-destructive">
          {error}
        </p>
      ) : null}
    </div>
  );
}
