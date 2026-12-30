import { ChevronDownIcon, ChevronUpIcon, SearchIcon, XIcon } from "lucide-react";
import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import { Button } from "@foundation/ui/components/button";
import { Spinner } from "@foundation/ui/components/spinner";
import type { PdfFindState, PdfMatches } from "@foundation/ui/hooks/use-pdf-document";
import { useDebouncedCallback } from "@foundation/ui/hooks/use-debounced-callback";
import { cn } from "@foundation/ui/lib/utils";

type PdfSearchBarProps = {
  matches: PdfMatches;
  findState: PdfFindState | null;
  onFind: (query: string, options?: { again?: boolean; previous?: boolean }) => void;
  onClose: () => void;
  className?: string;
};

/**
 * A busca no texto do PDF: procura enquanto se digita, marca todas as ocorrências e anda entre elas por Enter
 * (Shift + Enter volta) ou pelas setas. Esc fecha a busca e limpa as marcas, sem fechar o documento.
 */
export function PdfSearchBar({ matches, findState, onFind, onClose, className }: PdfSearchBarProps) {
  const input = useRef<HTMLInputElement | null>(null);
  const [query, setQuery] = useState("");
  const search = useDebouncedCallback((value: string) => onFind(value), 200);

  useEffect(() => {
    input.current?.focus();
    input.current?.select();
  }, []);

  const step = (previous: boolean) => {
    if (query.trim() !== "") onFind(query, { again: true, previous });
  };

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === "Enter") {
      event.preventDefault();
      search.cancel();
      // O primeiro Enter busca o que foi digitado (sem esperar a pausa); os seguintes andam entre as ocorrências.
      if (matches.total === 0 && findState === null) onFind(query);
      else step(event.shiftKey);
    }
  };

  const typed = query.trim() !== "";
  const pending = typed && findState === "pending";
  const none = typed && findState === "not-found";

  return (
    <search
      className={cn(
        "flex items-center gap-1 rounded-lg border bg-popover p-1 pl-2.5 text-popover-foreground shadow-md",
        className,
      )}
    >
      <SearchIcon aria-hidden className="size-4 shrink-0 text-muted-foreground" />
      <input
        ref={input}
        type="search"
        value={query}
        onChange={(event) => {
          setQuery(event.target.value);
          search.run(event.target.value);
        }}
        onKeyDown={onKeyDown}
        placeholder="Buscar no documento"
        aria-label="Buscar no documento"
        aria-invalid={none || undefined}
        enterKeyHint="search"
        className="h-8 min-w-0 flex-1 bg-transparent text-sm outline-none placeholder:text-muted-foreground [&::-webkit-search-cancel-button]:hidden"
      />
      <span
        aria-live="polite"
        className={cn(
          "shrink-0 px-1 text-xs whitespace-nowrap text-muted-foreground tabular-nums",
          none && "text-destructive",
        )}
      >
        {pending ? (
          <Spinner className="size-3.5" aria-label="Procurando" />
        ) : none ? (
          "Nada encontrado"
        ) : typed && matches.total > 0 ? (
          `${matches.current} de ${matches.total}`
        ) : null}
      </span>
      <Button
        variant="ghost"
        size="icon-sm"
        aria-label="Ocorrência anterior"
        disabled={matches.total === 0}
        onClick={() => step(true)}
      >
        <ChevronUpIcon />
      </Button>
      <Button
        variant="ghost"
        size="icon-sm"
        aria-label="Próxima ocorrência"
        disabled={matches.total === 0}
        onClick={() => step(false)}
      >
        <ChevronDownIcon />
      </Button>
      <Button variant="ghost" size="icon-sm" aria-label="Fechar a busca" onClick={onClose}>
        <XIcon />
      </Button>
    </search>
  );
}
