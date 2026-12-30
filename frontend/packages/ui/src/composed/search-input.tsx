import { SearchIcon, XIcon } from "lucide-react";
import { useState } from "react";
import {
  InputGroup,
  InputGroupAddon,
  InputGroupButton,
  InputGroupInput,
} from "@foundation/ui/components/input-group";
import { useDebouncedCallback } from "@foundation/ui/hooks/use-debounced-callback";

type SearchInputProps = {
  /** Busca em vigor (normalmente vinda da URL). */
  value: string;
  /** Chamado quando a pessoa para de digitar, com o texto já sem espaços nas pontas. */
  onCommit: (value: string) => void;
  label: string;
  placeholder?: string;
  debounceMs?: number;
  maxLength?: number;
  className?: string;
};

/**
 * Campo de busca para listas. A digitação é local e imediata; `onCommit` só dispara quando a
 * pessoa para de digitar. Se `value` mudar por fora (voltar/avançar do navegador, um link), o
 * campo acompanha, sem atropelar o que está sendo digitado.
 */
export function SearchInput({
  value,
  onCommit,
  label,
  placeholder,
  debounceMs = 300,
  maxLength = 100,
  className,
}: SearchInputProps) {
  const [input, setInput] = useState(value);
  const [seenValue, setSeenValue] = useState(value);
  // Valores que este campo enviou e que ainda não "voltaram" por `value`.
  const [sent, setSent] = useState<string[]>([]);

  if (value !== seenValue) {
    setSeenValue(value);
    const echoIndex = sent.indexOf(value);
    if (echoIndex >= 0) {
      // É o eco de algo que nós mesmos enviamos: não mexe no texto em digitação.
      setSent(sent.slice(echoIndex + 1));
    } else {
      // Mudou por fora: o campo passa a mostrar a busca em vigor.
      setSent([]);
      setInput(value);
    }
  }

  function commit(next: string) {
    const latest = sent.at(-1) ?? value;
    if (next !== latest) {
      setSent([...sent, next]);
      onCommit(next);
    }
  }

  const debouncedCommit = useDebouncedCallback(commit, debounceMs);

  function clear() {
    debouncedCommit.cancel();
    setInput("");
    commit("");
  }

  return (
    <InputGroup className={className}>
      <InputGroupAddon>
        <SearchIcon />
      </InputGroupAddon>
      <InputGroupInput
        type="search"
        value={input}
        onChange={(event) => {
          setInput(event.target.value);
          debouncedCommit.run(event.target.value.trim());
        }}
        placeholder={placeholder}
        aria-label={label}
        maxLength={maxLength}
        className="[&::-webkit-search-cancel-button]:hidden"
      />
      {input ? (
        <InputGroupAddon align="inline-end">
          <InputGroupButton size="icon-xs" onClick={clear} aria-label="Limpar busca">
            <XIcon />
          </InputGroupButton>
        </InputGroupAddon>
      ) : null}
    </InputGroup>
  );
}
