import { XIcon } from "lucide-react";
import { useId, useRef, useState, type KeyboardEvent } from "react";
import { cn } from "@foundation/ui/lib/utils";

export type Token = {
  key: string;
  label: string;
  /** O que aparece ao lado, menor (o endereço, quando o rótulo é o nome). */
  detail?: string;
  /** Marcada como errada (endereço inválido): vermelha e anunciada. */
  invalid?: boolean;
};

export type TokenInputProps = {
  /** O nome do campo, visível à esquerda ("Para", "Cc"). */
  label: string;
  tokens: Token[];
  /** O texto digitado virou ficha (Enter, vírgula, ponto e vírgula, Tab ou saindo do campo). */
  onAdd: (text: string) => void;
  onRemove: (key: string) => void;
  /** Sugestões para o que está sendo digitado; escolher uma vira ficha. */
  suggestions?: Token[];
  onQueryChange?: (query: string) => void;
  onPick?: (token: Token) => void;
  placeholder?: string;
  autoFocus?: boolean;
  disabled?: boolean;
  className?: string;
};

/**
 * Um campo que junta itens em fichas, como os destinatários de um e-mail: digita, confirma, vira
 * ficha; Backspace no campo vazio tira a última. Com sugestões, é um combobox: as setas andam pela
 * lista e Enter escolhe.
 */
export function TokenInput({
  label,
  tokens,
  onAdd,
  onRemove,
  suggestions = [],
  onQueryChange,
  onPick,
  placeholder,
  autoFocus,
  disabled,
  className,
}: TokenInputProps) {
  const [text, setText] = useState("");
  const [active, setActive] = useState(0);
  const input = useRef<HTMLInputElement>(null);
  const id = useId();
  const listId = `${id}-sugestoes`;
  const open = text.trim().length > 0 && suggestions.length > 0;

  const change = (value: string) => {
    setText(value);
    setActive(0);
    onQueryChange?.(value);
  };

  const commit = () => {
    const value = text.trim();
    if (value) {
      onAdd(value);
      change("");
    }
  };

  const pick = (token: Token) => {
    onPick?.(token);
    change("");
    input.current?.focus();
  };

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (open && (event.key === "ArrowDown" || event.key === "ArrowUp")) {
      event.preventDefault();
      setActive(
        (current) =>
          (current + (event.key === "ArrowDown" ? 1 : -1) + suggestions.length) % suggestions.length,
      );
      return;
    }
    if (open && event.key === "Enter") {
      event.preventDefault();
      pick(suggestions[active]!);
      return;
    }
    if (event.key === "Escape" && open) {
      change("");
      return;
    }
    if (["Enter", ",", ";"].includes(event.key) || (event.key === "Tab" && text.trim())) {
      if (text.trim()) {
        event.preventDefault();
        commit();
      }
      return;
    }
    if (event.key === "Backspace" && !text && tokens.length > 0) {
      onRemove(tokens.at(-1)!.key);
    }
  };

  return (
    <div className={cn("relative flex min-w-0 items-start gap-2 py-1", className)}>
      <label htmlFor={id} className="shrink-0 pt-1.5 text-sm text-muted-foreground">
        {label}
      </label>
      <div className="flex min-w-0 flex-1 flex-wrap items-center gap-1">
        <ul className="contents" aria-label={label}>
          {tokens.map((token) => (
            <li
              key={token.key}
              className={cn(
                "inline-flex max-w-full min-w-0 items-center gap-1 rounded-full border bg-muted py-0.5 pr-0.5 pl-2.5 text-sm",
                token.invalid && "border-destructive/60 bg-destructive/10 text-destructive",
              )}
            >
              <span className="min-w-0 truncate">
                {token.label}
                {token.detail ? (
                  <span className="ml-1 text-xs text-muted-foreground">{token.detail}</span>
                ) : null}
              </span>
              {token.invalid ? <span className="sr-only">(endereço inválido)</span> : null}
              <button
                type="button"
                disabled={disabled}
                onClick={() => onRemove(token.key)}
                aria-label={`Tirar ${token.label}`}
                className="flex size-5 shrink-0 items-center justify-center rounded-full text-muted-foreground outline-none hover:bg-foreground/10 hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring/50 pointer-coarse:size-7"
              >
                <XIcon className="size-3.5" aria-hidden />
              </button>
            </li>
          ))}
        </ul>
        <input
          ref={input}
          id={id}
          value={text}
          disabled={disabled}
          autoFocus={autoFocus}
          placeholder={tokens.length === 0 ? placeholder : undefined}
          onChange={(event) => change(event.target.value)}
          onKeyDown={onKeyDown}
          onBlur={commit}
          onPaste={(event) => {
            const pasted = event.clipboardData.getData("text");
            if (/[,;\n]/.test(pasted)) {
              event.preventDefault();
              onAdd(pasted);
            }
          }}
          role={onQueryChange ? "combobox" : undefined}
          aria-expanded={onQueryChange ? open : undefined}
          aria-controls={open ? listId : undefined}
          aria-autocomplete={onQueryChange ? "list" : undefined}
          aria-activedescendant={open ? `${listId}-${active}` : undefined}
          autoComplete="off"
          // `text-base` no celular: com fonte menor que 16px o iOS dá zoom na tela ao focar o campo.
          className="h-8 min-w-32 flex-1 bg-transparent text-base outline-none placeholder:text-muted-foreground md:text-sm"
        />
      </div>
      {open ? (
        <ul
          id={listId}
          role="listbox"
          aria-label={`Sugestões para ${label}`}
          className="absolute top-full right-0 left-0 z-30 mt-1 max-h-64 overflow-y-auto rounded-md border bg-popover p-1 text-popover-foreground shadow-md"
        >
          {suggestions.map((suggestion, index) => (
            <li
              key={suggestion.key}
              id={`${listId}-${index}`}
              role="option"
              aria-selected={index === active}
              // mousedown: escolhe antes de o campo perder o foco (e virar ficha com o texto pela metade).
              onMouseDown={(event) => {
                event.preventDefault();
                pick(suggestion);
              }}
              onMouseEnter={() => setActive(index)}
              className={cn(
                "flex cursor-pointer flex-col rounded-sm px-2 py-1.5 text-sm pointer-coarse:py-2.5",
                index === active && "bg-accent text-accent-foreground",
              )}
            >
              <span className="truncate">{suggestion.label}</span>
              {suggestion.detail ? (
                <span className="truncate text-xs text-muted-foreground">{suggestion.detail}</span>
              ) : null}
            </li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}
