import {
  useId,
  useMemo,
  useRef,
  useState,
  type ComponentProps,
  type KeyboardEvent,
  type ReactNode,
  type SyntheticEvent,
} from "react";
import { cn } from "cn";
import { Textarea } from "@foundation/ui/components/textarea";
import {
  findMentionQuery,
  initials,
  insertMention,
  matchPeople,
  type MentionPerson,
  type MentionQuery,
} from "@foundation/ui/lib/mentions";

export type { MentionPerson } from "@foundation/ui/lib/mentions";

type MentionTextareaProps = Omit<ComponentProps<"textarea">, "value" | "onChange" | "defaultValue"> & {
  value: string;
  onValueChange: (value: string) => void;
  /** Quem pode ser marcado. Enquanto carrega, passe uma lista vazia: o "@" só não sugere ninguém. */
  people: readonly MentionPerson[];
  /** Avisa quem foi escolhido na lista (quem usa guarda, para saber a quem cada "@Nome" se refere). */
  onMention?: (person: MentionPerson) => void;
  /**
   * O que dizer quando o "@" não tem ninguém para sugerir (a pessoa está sozinha na equipe). Sem
   * isto, o "@" fica calado. Passe só depois de a lista carregar, para não dizer "ninguém" à toa.
   */
  emptyState?: ReactNode;
};

/**
 * Um campo de texto em que digitar "@" sugere pessoas. É uma combobox: setas escolhem, Enter ou Tab
 * confirmam, Esc fecha sem mexer no texto, e o leitor de tela acompanha a opção ativa. Clicar ou
 * tocar numa pessoa não tira o foco do campo. Fora da lista, as teclas seguem para quem usa
 * (`onKeyDown`), então atalhos como Ctrl+Enter continuam valendo.
 */
export function MentionTextarea({
  value,
  onValueChange,
  people,
  onMention,
  emptyState,
  onKeyDown,
  onSelect,
  onBlur,
  className,
  ...props
}: MentionTextareaProps) {
  const textarea = useRef<HTMLTextAreaElement>(null);
  const notice = useRef<HTMLDivElement>(null);
  const listId = useId();
  const [tracked, setQuery] = useState<MentionQuery | null>(null);
  const [active, setActive] = useState(0);
  // Esc (ou escolher alguém) fecha a lista para aquele "@": ela só volta num "@" novo.
  const [dismissedAt, setDismissedAt] = useState<number | null>(null);

  // Quem usa pode trocar o texto por fora (limpar depois de salvar): a menção só vale enquanto o
  // texto ainda tem aquele "@" com o que foi digitado depois dele.
  const query = tracked && value.slice(tracked.start, tracked.end) === `@${tracked.query}` ? tracked : null;

  const suggestions = useMemo(() => (query ? matchPeople(people, query.query) : []), [people, query]);
  const typing = query !== null && query.start !== dismissedAt;
  const open = typing && people.length > 0;
  // Sem ninguém para marcar, o "@" explica por quê em vez de não fazer nada.
  const alone = typing && people.length === 0 && emptyState != null;
  const activeIndex = Math.min(active, Math.max(suggestions.length - 1, 0));
  const optionId = (index: number) => `${listId}-option-${index}`;

  const track = (element: HTMLTextAreaElement) => {
    const next = findMentionQuery(element.value, element.selectionStart ?? element.value.length);
    if (next?.start !== query?.start) {
      setActive(0);
      setDismissedAt(null);
    }
    setQuery(next);
  };

  const pick = (person: MentionPerson) => {
    if (!query) return;
    const inserted = insertMention(value, query, person);
    onValueChange(inserted.text);
    onMention?.(person);
    setDismissedAt(query.start);
    setQuery(null);
    requestAnimationFrame(() => {
      textarea.current?.focus();
      textarea.current?.setSelectionRange(inserted.caret, inserted.caret);
    });
  };

  const handleKeyDown = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    if ((open || alone) && !event.nativeEvent.isComposing) {
      if (event.key === "Escape") {
        // Fecha só a lista: o diálogo ou a edição em volta não devem fechar junto.
        event.preventDefault();
        event.stopPropagation();
        setDismissedAt(query!.start);
        return;
      }
      if (open && suggestions.length > 0) {
        if (event.key === "ArrowDown" || event.key === "ArrowUp") {
          event.preventDefault();
          const step = event.key === "ArrowDown" ? 1 : -1;
          setActive((activeIndex + step + suggestions.length) % suggestions.length);
          return;
        }
        if (
          (event.key === "Enter" && !event.ctrlKey && !event.metaKey && !event.shiftKey) ||
          event.key === "Tab"
        ) {
          event.preventDefault();
          pick(suggestions[activeIndex]!);
          return;
        }
      }
    }
    onKeyDown?.(event);
  };

  return (
    <div className="relative">
      <Textarea
        {...props}
        ref={textarea}
        value={value}
        role="combobox"
        aria-autocomplete="list"
        aria-expanded={open}
        aria-controls={open ? listId : undefined}
        aria-activedescendant={open && suggestions.length > 0 ? optionId(activeIndex) : undefined}
        className={className}
        onChange={(event) => {
          onValueChange(event.target.value);
          track(event.target);
        }}
        onSelect={(event: SyntheticEvent<HTMLTextAreaElement>) => {
          track(event.currentTarget);
          onSelect?.(event);
        }}
        onKeyDown={handleKeyDown}
        onBlur={(event) => {
          // Tab leva ao aviso de "ninguém para marcar" (e ao link dele) sem fechá-lo.
          if (!notice.current?.contains(event.relatedTarget)) setQuery(null);
          onBlur?.(event);
        }}
      />
      {open ? (
        <div
          id={listId}
          role="listbox"
          aria-label="Pessoas da equipe"
          className="absolute inset-x-0 top-full z-50 mt-1 max-h-64 overflow-y-auto rounded-lg bg-popover p-1 text-popover-foreground shadow-md ring-1 ring-foreground/10 sm:right-auto sm:w-72"
        >
          {suggestions.length === 0 ? (
            <p className="px-2 py-1.5 text-sm text-muted-foreground">
              Ninguém da equipe com “{query!.query.trim()}”
            </p>
          ) : (
            suggestions.map((person, index) => (
              <div
                key={person.id}
                id={optionId(index)}
                role="option"
                aria-selected={index === activeIndex}
                // O mousedown tiraria o foco do campo antes do clique: a escolha acontece aqui.
                onPointerDown={(event) => {
                  event.preventDefault();
                  pick(person);
                }}
                onPointerEnter={() => setActive(index)}
                className={cn(
                  "flex cursor-default items-center gap-2 rounded-md px-2 py-1.5 text-sm select-none pointer-coarse:py-2.5",
                  index === activeIndex && "bg-accent text-accent-foreground",
                )}
              >
                <span
                  aria-hidden="true"
                  className="flex size-6 shrink-0 items-center justify-center rounded-full bg-primary/10 text-xs font-semibold text-primary"
                >
                  {initials(person.name)}
                </span>
                <span className="truncate">{person.name}</span>
              </div>
            ))
          )}
        </div>
      ) : null}
      {alone ? (
        // O mousedown tiraria o foco do campo e fecharia o aviso antes de o link receber o clique. Não
        // é uma interação: só segura o foco onde está (o teclado chega ao link pelo Tab).
        // eslint-disable-next-line jsx-a11y/no-static-element-interactions
        <div
          ref={notice}
          onMouseDown={(event) => event.preventDefault()}
          onBlur={(event) => {
            if (!notice.current?.contains(event.relatedTarget) && event.relatedTarget !== textarea.current) {
              setQuery(null);
            }
          }}
          className="absolute inset-x-0 top-full z-50 mt-1 rounded-lg bg-popover p-3 text-sm text-popover-foreground shadow-md ring-1 ring-foreground/10 sm:right-auto sm:w-80"
        >
          <div role="status">{emptyState}</div>
        </div>
      ) : null}
    </div>
  );
}
