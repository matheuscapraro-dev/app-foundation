import { useId, type ReactNode } from "react";
import { Checkbox } from "@foundation/ui/components/checkbox";

/** Um grupo de um painel de filtros: o título (com uma ação ao lado, se houver) e as opções. */
export function FilterSection({
  title,
  action,
  children,
}: {
  title: string;
  action?: ReactNode;
  children: ReactNode;
}) {
  return (
    <fieldset className="grid gap-1">
      <legend className="mb-1 flex w-full items-center justify-between gap-2 text-xs font-medium text-muted-foreground">
        {title}
        {action}
      </legend>
      {children}
    </fieldset>
  );
}

/** Uma opção marcável de um filtro; a linha inteira é o alvo do clique. */
export function FilterCheck({
  label,
  checked,
  onChange,
}: {
  label: ReactNode;
  checked: boolean;
  onChange: () => void;
}) {
  const id = useId();
  return (
    <div className="flex min-h-8 items-center gap-2 rounded-md px-1.5 hover:bg-muted pointer-coarse:min-h-10">
      <Checkbox id={id} checked={checked} onCheckedChange={onChange} />
      <label htmlFor={id} className="flex min-w-0 flex-1 cursor-pointer truncate text-sm">
        {label}
      </label>
    </div>
  );
}
