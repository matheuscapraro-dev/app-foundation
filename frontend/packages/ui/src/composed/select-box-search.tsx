// A lista longa do SelectBox: um balão com busca no topo (cmdk), a mesma do `SearchPicker`. Fica
// num arquivo próprio para o cmdk só ser baixado pelas telas que têm uma lista com busca.
import { ChevronDownIcon } from "lucide-react";
import { useId, useMemo, useState } from "react";
import {
  Command,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
} from "@foundation/ui/components/command";
import { Popover, PopoverContent, PopoverTrigger } from "@foundation/ui/components/popover";
import { searchGroups } from "@foundation/ui/composed/select-box-filter";
import {
  OptionContent,
  TriggerText,
  type OptionGroup,
  type SelectBoxOption,
} from "@foundation/ui/composed/select-box-parts";

type SearchableListProps<Value extends string> = {
  groups: OptionGroup<Value>[];
  selected: SelectBoxOption<Value> | null;
  onValueChange: (value: Value | null) => void;
  placeholder: string;
  searchPlaceholder: string;
  emptyLabel: string;
  disabled: boolean | undefined;
  defaultOpen: boolean;
  onOpenChange: ((open: boolean) => void) | undefined;
  triggerProps: {
    id?: string;
    name?: string;
    "aria-label"?: string;
    "aria-invalid"?: true | undefined;
    "aria-describedby"?: string;
  };
  triggerClassName: string;
};

export default function SearchableList<Value extends string>({
  groups,
  selected,
  onValueChange,
  placeholder,
  searchPlaceholder,
  emptyLabel,
  disabled,
  defaultOpen,
  onOpenChange,
  triggerProps,
  triggerClassName,
}: SearchableListProps<Value>) {
  const [open, setOpen] = useState(defaultOpen);
  const [search, setSearch] = useState("");
  const listId = useId();
  const { name, ...aria } = triggerProps;
  // A busca filtra e ordena aqui (por relevância, grupos inclusive); o cmdk só cuida do teclado.
  const shown = useMemo(() => searchGroups(groups, search), [groups, search]);

  const changeOpen = (next: boolean) => {
    setOpen(next);
    if (!next) setSearch("");
    onOpenChange?.(next);
  };

  return (
    <Popover open={open} onOpenChange={changeOpen}>
      <PopoverTrigger
        disabled={disabled}
        render={
          <button
            type="button"
            role="combobox"
            aria-expanded={open}
            aria-controls={listId}
            aria-haspopup="listbox"
            {...aria}
            className={triggerClassName}
          />
        }
      >
        <TriggerText option={selected} placeholder={placeholder} />
        <ChevronDownIcon className="text-muted-foreground" />
      </PopoverTrigger>
      {name ? <input type="hidden" name={name} value={selected?.value ?? ""} /> : null}
      <PopoverContent align="start" className="w-(--anchor-width) max-w-[calc(100vw-2rem)] min-w-64 p-0">
        <Command loop shouldFilter={false}>
          <CommandInput placeholder={searchPlaceholder} value={search} onValueChange={setSearch} />
          <CommandList id={listId}>
            <CommandEmpty>{emptyLabel}</CommandEmpty>
            {shown.map(({ title, items }) => (
              <CommandGroup key={title ?? ""} heading={title}>
                {items.map((option) => (
                  <CommandItem
                    key={option.value}
                    value={option.value}
                    disabled={option.disabled}
                    data-checked={option.value === selected?.value}
                    onSelect={() => {
                      onValueChange(option.value);
                      changeOpen(false);
                    }}
                  >
                    <OptionContent option={option} />
                  </CommandItem>
                ))}
              </CommandGroup>
            ))}
          </CommandList>
        </Command>
      </PopoverContent>
    </Popover>
  );
}
