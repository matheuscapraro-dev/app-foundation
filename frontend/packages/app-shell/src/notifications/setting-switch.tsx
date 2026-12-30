import { useId, type ReactNode, type RefObject } from "react";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { Switch } from "@foundation/ui/components/switch";

/** Um interruptor com o nome e a explicação ligados a ele (o leitor de tela lê os dois). */
export function SettingSwitch({
  label,
  description,
  checked,
  disabled,
  switchRef,
  onChange,
}: {
  label: string;
  description: ReactNode;
  /** Indefinido enquanto carrega. */
  checked: boolean | undefined;
  disabled?: boolean;
  switchRef?: RefObject<HTMLElement | null>;
  onChange: (on: boolean) => void;
}) {
  const labelId = useId();
  const descriptionId = useId();

  return (
    <div className="flex items-start justify-between gap-4">
      <div className="grid gap-1">
        <span id={labelId} className="text-sm font-medium">
          {label}
        </span>
        <span id={descriptionId} className="text-sm text-muted-foreground">
          {description}
        </span>
      </div>
      {checked === undefined ? (
        <Skeleton className="mt-0.5 h-5 w-9 shrink-0 rounded-full" aria-label="Carregando a preferência" />
      ) : (
        <Switch
          ref={switchRef}
          className="mt-0.5"
          aria-labelledby={labelId}
          aria-describedby={descriptionId}
          checked={checked}
          disabled={disabled}
          onCheckedChange={onChange}
        />
      )}
    </div>
  );
}
