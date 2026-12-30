import { UploadIcon } from "lucide-react";
import { useRef, useState, type DragEvent, type ReactNode } from "react";
import { cn } from "@foundation/ui/lib/utils";

type FileDropAreaProps = {
  /** Os arquivos soltos. Sem ela, a área não aceita nada (quem não pode enviar). */
  onFiles?: (files: File[]) => void;
  /** O que aparece no destaque enquanto os arquivos passam por cima ("Soltar para substituir"). */
  label: ReactNode;
  /**
   * Tipos de arrasto que não são arquivos do computador, mesmo trazendo arquivos (as linhas de uma
   * lista arrastadas para uma pasta): a área não reage a eles.
   */
  ignoreTypes?: readonly string[];
  /** Como tirar os arquivos do que foi solto; o padrão é a lista de arquivos do navegador. */
  extractFiles?: (data: DataTransfer) => File[];
  /** Chamado na primeira vez que arquivos passam por cima: bom momento para baixar o que o envio usa. */
  onDragStart?: () => void;
  className?: string;
  children: ReactNode;
};

/**
 * Faz de um pedaço da tela um lugar onde soltar arquivos do computador, sem uma caixa de arrastar
 * ocupando espaço: enquanto eles passam por cima, um destaque diz o que vai acontecer. Uma área
 * dentro de outra (a linha de um documento dentro da lista) fica com o arquivo, e a de fora não se
 * acende. Quem não arrasta (teclado, toque) precisa de um botão de enviar ao lado.
 */
export function FileDropArea({
  onFiles,
  label,
  ignoreTypes = [],
  extractFiles = (data) => Array.from(data.files),
  onDragStart,
  className,
  children,
}: FileDropAreaProps) {
  // Contar as entradas e saídas: passar por cima de um filho também dispara "saiu" no pai.
  const depth = useRef(0);
  const [over, setOver] = useState(false);

  // Sem `onFiles`, nada é aceito; a estrutura é a mesma nos dois casos, para o conteúdo não ser
  // montado de novo quando a área passa a aceitar (as regras do envio chegam depois da lista).
  const carriesFiles = (event: DragEvent) =>
    onFiles !== undefined &&
    !ignoreTypes.some((type) => event.dataTransfer.types.includes(type)) &&
    (event.dataTransfer.types.includes("Files") ||
      Array.from(event.dataTransfer.items ?? []).some((item) => item.kind === "file"));

  return (
    <div
      data-slot="file-drop-area"
      data-dragging={(onFiles && over) || undefined}
      className={cn("relative", className)}
      onDragEnter={(event) => {
        if (!carriesFiles(event)) return;
        event.stopPropagation();
        if (depth.current++ === 0) onDragStart?.();
        setOver(true);
      }}
      onDragOver={(event) => {
        if (!carriesFiles(event)) return;
        event.preventDefault();
        event.stopPropagation();
        event.dataTransfer.dropEffect = "copy";
      }}
      onDragLeave={(event) => {
        if (!carriesFiles(event)) return;
        event.stopPropagation();
        depth.current = Math.max(0, depth.current - 1);
        if (depth.current === 0) setOver(false);
      }}
      onDrop={(event) => {
        if (!carriesFiles(event)) return;
        event.preventDefault();
        event.stopPropagation();
        depth.current = 0;
        setOver(false);
        const files = extractFiles(event.dataTransfer);
        if (files.length > 0) onFiles?.(files);
      }}
    >
      {children}
      {onFiles && over ? (
        <div
          aria-hidden
          className="pointer-events-none absolute inset-0 z-10 grid place-items-center rounded-xl border-2 border-dashed border-primary bg-primary/5 backdrop-blur-[1px]"
        >
          <span className="flex items-center gap-2 rounded-lg bg-background px-3 py-2 text-sm font-medium shadow-sm">
            <UploadIcon className="size-4 text-primary" />
            {label}
          </span>
        </div>
      ) : null}
    </div>
  );
}
