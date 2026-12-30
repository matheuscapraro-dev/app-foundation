import { Select as SelectPrimitive } from "@base-ui/react/select";
import { CheckIcon, ChevronDownIcon, XIcon } from "lucide-react";
import { lazy, Suspense } from "react";
import { Button } from "@foundation/ui/components/button";
import { SelectContent, SelectGroup, SelectLabel } from "@foundation/ui/components/select";
import { fieldTriggerVariants, type FieldTriggerSize } from "@foundation/ui/lib/field-trigger";
import { cn } from "@foundation/ui/lib/utils";
import {
  OptionContent,
  TriggerText,
  type OptionGroup,
  type SelectBoxOption,
} from "@foundation/ui/composed/select-box-parts";

export type { SelectBoxOption } from "@foundation/ui/composed/select-box-parts";

// A lista com busca (cmdk) só é baixada pelas telas que têm uma.
const SearchableList = lazy(() => import("@foundation/ui/composed/select-box-search"));

export type SelectBoxProps<Value extends string = string> = {
  options: readonly SelectBoxOption<Value>[];
  /** A opção escolhida; nulo ou vazio quando não há. */
  value: Value | null | undefined;
  onValueChange: (value: Value | null) => void;
  /** O texto do gatilho enquanto nada foi escolhido. */
  placeholder?: string;
  /** Mostra o botão de tirar a escolha. */
  clearable?: boolean;
  /** Busca no topo da lista. Por padrão, liga sozinha com mais de 8 opções. */
  searchable?: boolean;
  searchPlaceholder?: string;
  /** O que a busca diz quando nada casa. */
  emptyLabel?: string;
  size?: FieldTriggerSize;
  /** `auto`: o gatilho tem a largura do texto (filtros numa linha); `full` (padrão) ocupa a coluna. */
  width?: "full" | "auto";
  disabled?: boolean;
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean) => void;
  className?: string;
  id?: string;
  name?: string;
  "aria-label"?: string;
  "aria-invalid"?: true | undefined;
  "aria-describedby"?: string;
};

const SEARCH_FROM = 9;

/**
 * O seletor do ecossistema: escolha única numa lista com a cara do app, no lugar do `<select>` do
 * navegador. Poucas opções abrem uma lista simples (teclado e digitar a inicial incluídos); muitas
 * ganham busca no topo. Opções podem ter ícone, linha de descrição e grupo. Só o controle: o rótulo
 * e o erro ficam com quem usa (`FormField`, `aria-label`).
 */
export function SelectBox<Value extends string = string>({
  options,
  value,
  onValueChange,
  placeholder = "Selecionar",
  clearable = false,
  searchable,
  searchPlaceholder = "Buscar...",
  emptyLabel = "Nada encontrado.",
  size = "default",
  width = "full",
  disabled,
  defaultOpen = false,
  onOpenChange,
  className,
  ...triggerProps
}: SelectBoxProps<Value>) {
  const selected = options.find((option) => option.value === value) ?? null;
  const label = triggerProps["aria-label"];
  const withSearch = searchable ?? options.length >= SEARCH_FROM;
  const groups = groupOptions(options);
  const showClear = clearable && selected && !disabled;

  const trigger = cn(
    fieldTriggerVariants({ size }),
    width === "auto" && "w-fit max-w-full",
    showClear && "pr-9",
  );

  return (
    <div
      className={cn("relative min-w-0", width === "auto" ? "inline-flex max-w-full" : "w-full", className)}
    >
      {withSearch ? (
        <Suspense
          fallback={
            <button type="button" disabled={disabled} className={trigger} aria-label={label}>
              <TriggerText option={selected} placeholder={placeholder} />
              <ChevronDownIcon className="text-muted-foreground" />
            </button>
          }
        >
          <SearchableList
            // O lazy perde o tipo genérico; as opções e a escolha são as mesmas de `Value`.
            onValueChange={onValueChange as (value: string | null) => void}
            {...{ groups, selected, placeholder, searchPlaceholder, emptyLabel, disabled }}
            {...{ defaultOpen, onOpenChange, triggerProps, triggerClassName: trigger }}
          />
        </Suspense>
      ) : (
        <SelectPrimitive.Root
          items={options.map((option) => ({ value: option.value, label: option.label }))}
          value={selected ? selected.value : null}
          onValueChange={(next) => onValueChange((next as Value | null) ?? null)}
          disabled={disabled}
          name={triggerProps.name}
          defaultOpen={defaultOpen}
          onOpenChange={(open) => onOpenChange?.(open)}
        >
          <SelectPrimitive.Trigger
            id={triggerProps.id}
            aria-label={triggerProps["aria-label"]}
            aria-invalid={triggerProps["aria-invalid"]}
            aria-describedby={triggerProps["aria-describedby"]}
            data-slot="select-trigger"
            className={trigger}
          >
            <TriggerText option={selected} placeholder={placeholder} />
            <SelectPrimitive.Icon render={<ChevronDownIcon className="text-muted-foreground" />} />
          </SelectPrimitive.Trigger>
          <SelectContent alignItemWithTrigger={false} align="start" className="min-w-(--anchor-width)">
            {groups.map(({ title, items }) => {
              const rows = items.map((option) => (
                <SelectPrimitive.Item
                  key={option.value}
                  value={option.value}
                  label={option.label}
                  disabled={option.disabled}
                  className={itemClass}
                >
                  <OptionContent option={option} />
                  <SelectPrimitive.ItemIndicator className="ml-auto flex size-4 items-center justify-center">
                    <CheckIcon />
                  </SelectPrimitive.ItemIndicator>
                </SelectPrimitive.Item>
              ));
              return title ? (
                <SelectGroup key={title}>
                  <SelectLabel>{title}</SelectLabel>
                  {rows}
                </SelectGroup>
              ) : (
                rows
              );
            })}
          </SelectContent>
        </SelectPrimitive.Root>
      )}
      {showClear ? (
        <Button
          type="button"
          variant="ghost"
          size="icon-xs"
          aria-label={label ? `Limpar ${label.toLowerCase()}` : "Limpar a escolha"}
          className="absolute top-1/2 right-1 -translate-y-1/2 text-muted-foreground"
          onClick={() => onValueChange(null)}
        >
          <XIcon />
        </Button>
      ) : null}
    </div>
  );
}

const itemClass =
  "relative flex w-full cursor-default items-center gap-2 rounded-md py-1.5 pr-2 pl-2 text-sm outline-hidden select-none data-highlighted:bg-accent data-highlighted:text-accent-foreground data-disabled:pointer-events-none data-disabled:opacity-50 pointer-coarse:py-2.5 [&_svg]:pointer-events-none [&_svg]:shrink-0 [&_svg:not([class*='size-'])]:size-4";

function groupOptions<Value extends string>(
  options: readonly SelectBoxOption<Value>[],
): OptionGroup<Value>[] {
  const groups = new Map<string | undefined, SelectBoxOption<Value>[]>();
  for (const option of options) {
    const items = groups.get(option.group) ?? [];
    items.push(option);
    groups.set(option.group, items);
  }
  return [...groups].map(([title, items]) => ({ title, items }));
}
