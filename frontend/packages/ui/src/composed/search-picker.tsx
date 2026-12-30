import { CheckIcon, ChevronDownIcon, PlusIcon, XIcon, type LucideIcon } from "lucide-react";
import { useId, useState, type ComponentProps } from "react";
import { Button } from "@foundation/ui/components/button";
import {
  Command,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
} from "@foundation/ui/components/command";
import { Popover, PopoverContent, PopoverTrigger } from "@foundation/ui/components/popover";
import { useDebouncedCallback } from "@foundation/ui/hooks/use-debounced-callback";
import { fieldTriggerVariants } from "@foundation/ui/lib/field-trigger";
import { cn } from "@foundation/ui/lib/utils";

export type PickedItem = { id: string; name: string };

export type SearchPickerOption = PickedItem & {
  /** Uma linha a mais, menor, para distinguir homônimos (telefone, CNPJ). */
  detail?: string;
};

type SearchPickerProps = Pick<
  ComponentProps<"button">,
  "id" | "name" | "aria-invalid" | "aria-describedby"
> & {
  value: PickedItem | null;
  onChange: (item: PickedItem | null) => void;
  /** O que já veio da busca para o termo atual. */
  options: readonly SearchPickerOption[];
  /** Situação da busca, para a lista dizer "Buscando..." ou o erro no lugar do vazio. */
  status: "pending" | "error" | "success";
  /** Avisa o termo digitado (já com espera) e se a lista está aberta: só busque com ela aberta. */
  onSearch: (term: string, open: boolean) => void;
  /** Cria um item com o que foi digitado e o escolhe. Sem isso, não aparece a opção de criar. */
  onCreate?: (term: string) => Promise<PickedItem>;
  icon: LucideIcon;
  placeholder: string;
  searchPlaceholder: string;
  emptyLabel: string;
  errorLabel: string;
  /** Rótulo do botão que tira a escolha (ex.: "Tirar o contato"). */
  clearLabel: string;
  /** Texto da opção de criar (ex.: (term) => `Criar empresa “${term}”`). */
  createLabel?: (term: string) => string;
  /** Já começa com a lista aberta (quem abre o seletor a partir de outro botão). */
  defaultOpen?: boolean;
  /** Avisa quando a lista abre ou fecha. */
  onOpenChange?: (open: boolean) => void;
};

/**
 * Escolhe um item buscando enquanto a pessoa digita, com a opção de criar um novo com o que foi
 * digitado. Não sabe de onde vêm os itens: quem usa faz a busca (`onSearch`) e entrega `options`.
 * É só o controle: rótulo e erro ficam com quem usa (`FormField`), como em qualquer campo.
 */
export function SearchPicker({
  value,
  onChange,
  options,
  status,
  onSearch,
  onCreate,
  icon: Icon,
  placeholder,
  searchPlaceholder,
  emptyLabel,
  errorLabel,
  clearLabel,
  createLabel,
  defaultOpen = false,
  onOpenChange,
  ...control
}: SearchPickerProps) {
  const [open, setOpen] = useState(defaultOpen);
  const listId = useId();
  const [input, setInput] = useState("");
  const [creating, setCreating] = useState(false);
  const commitTerm = useDebouncedCallback((term: string) => onSearch(term, true), 250);
  const term = input.trim();

  const changeOpen = (next: boolean) => {
    setOpen(next);
    onSearch(term, next);
    onOpenChange?.(next);
  };

  const pick = (item: PickedItem) => {
    onChange(item);
    changeOpen(false);
  };

  const create = async () => {
    if (!onCreate || !term || creating) return;
    setCreating(true);
    try {
      pick(await onCreate(term));
      setInput("");
    } catch {
      // Quem cria já avisou o erro; a lista continua aberta para tentar de novo.
    } finally {
      setCreating(false);
    }
  };

  const exactMatch = options.some((option) => option.name.toLowerCase() === term.toLowerCase());

  return (
    <div className="flex gap-2">
      <Popover open={open} onOpenChange={changeOpen}>
        <PopoverTrigger
          render={
            <button
              {...control}
              type="button"
              role="combobox"
              aria-expanded={open}
              aria-controls={listId}
              className={cn(fieldTriggerVariants(), "flex-1")}
            />
          }
        >
          <span className={value ? "truncate" : "truncate text-muted-foreground"}>
            {value ? value.name : placeholder}
          </span>
          <ChevronDownIcon className="text-muted-foreground" />
        </PopoverTrigger>
        <PopoverContent align="start" className="w-(--anchor-width) min-w-64 p-0">
          {/* A busca é feita por quem usa; a lista não filtra de novo o que já veio filtrado. */}
          <Command shouldFilter={false}>
            <CommandInput
              placeholder={searchPlaceholder}
              value={input}
              onValueChange={(text) => {
                setInput(text);
                commitTerm.run(text.trim());
              }}
            />
            <CommandList id={listId}>
              <CommandEmpty>
                {status === "pending" ? "Buscando..." : status === "error" ? errorLabel : emptyLabel}
              </CommandEmpty>
              <CommandGroup>
                {options.map((option) => (
                  <CommandItem
                    key={option.id}
                    value={option.id}
                    onSelect={() => pick({ id: option.id, name: option.name })}
                  >
                    <Icon />
                    <span className="grid min-w-0 flex-1">
                      <span className="truncate">{option.name}</span>
                      {option.detail ? (
                        <span className="truncate text-xs text-muted-foreground">{option.detail}</span>
                      ) : null}
                    </span>
                    {value?.id === option.id ? <CheckIcon className="ml-auto" /> : null}
                  </CommandItem>
                ))}
              </CommandGroup>
              {onCreate && createLabel && term && !exactMatch ? (
                <CommandGroup forceMount>
                  <CommandItem
                    value="__create__"
                    onSelect={() => void create()}
                    disabled={creating}
                    forceMount
                  >
                    <PlusIcon />
                    <span className="truncate">{creating ? "Criando..." : createLabel(term)}</span>
                  </CommandItem>
                </CommandGroup>
              ) : null}
            </CommandList>
          </Command>
        </PopoverContent>
      </Popover>
      {value ? (
        <Button
          type="button"
          variant="ghost"
          size="icon"
          onClick={() => onChange(null)}
          aria-label={clearLabel}
        >
          <XIcon />
        </Button>
      ) : null}
    </div>
  );
}
