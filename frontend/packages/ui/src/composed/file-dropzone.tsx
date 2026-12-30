import { UploadIcon } from "lucide-react";
import { useId, useRef, useState, type ClipboardEvent, type DragEvent, type ReactNode } from "react";
import { Button } from "@foundation/ui/components/button";
import { cn } from "@foundation/ui/lib/utils";

type FileDropzoneProps = {
  /** Chamado com os arquivos escolhidos, soltos ou colados (nunca vazio). */
  onFiles: (files: File[]) => void;
  /** Tipos aceitos, no formato do atributo `accept` (".pdf,image/png"). Só sugere ao seletor: quem usa confere. */
  accept?: string;
  multiple?: boolean;
  disabled?: boolean;
  /** O texto do botão. */
  label?: string;
  /** O que pode ser enviado ("PDF, DOCX ou imagens, até 50 MB"); lido também pelo leitor de tela. */
  hint?: ReactNode;
  /** Numa linha só (ícone, texto e botão lado a lado): para colunas estreitas, onde a área alta pesa. */
  compact?: boolean;
  className?: string;
};

/**
 * Onde a pessoa põe arquivos: arrastar e soltar, clicar ou tocar (no celular abre o seletor do
 * aparelho, com câmera e arquivos) e colar (Ctrl+V com a área focada). Tudo pelo teclado: o botão
 * abre o seletor. Feito com os eventos do navegador, sem biblioteca.
 */
export function FileDropzone({
  onFiles,
  accept,
  multiple = true,
  disabled = false,
  label = "Escolher arquivos",
  hint,
  compact = false,
  className,
}: FileDropzoneProps) {
  const input = useRef<HTMLInputElement>(null);
  const hintId = useId();
  // Contador, não booleano: entrar num filho dispara dragleave no pai antes do dragenter no filho.
  const [dragDepth, setDragDepth] = useState(0);
  const dragging = dragDepth > 0 && !disabled;

  const deliver = (list: FileList | null | undefined) => {
    const files = Array.from(list ?? []);
    if (disabled || files.length === 0) return;
    onFiles(multiple ? files : files.slice(0, 1));
  };

  const hasFiles = (event: DragEvent) => Array.from(event.dataTransfer.types).includes("Files");

  return (
    <div
      data-slot="file-dropzone"
      data-dragging={dragging || undefined}
      aria-disabled={disabled || undefined}
      className={cn(
        "rounded-lg border border-dashed text-center transition-colors",
        compact
          ? "flex flex-wrap items-center justify-center gap-x-2 gap-y-1 px-3 py-2.5"
          : "grid justify-items-center gap-2 px-4 py-5",
        "focus-within:border-ring",
        dragging ? "border-primary bg-primary/5" : "border-border",
        disabled && "opacity-60",
        className,
      )}
      onDragEnter={(event) => {
        if (!hasFiles(event)) return;
        event.preventDefault();
        setDragDepth((depth) => depth + 1);
      }}
      onDragOver={(event) => {
        if (!hasFiles(event)) return;
        event.preventDefault();
        event.dataTransfer.dropEffect = disabled ? "none" : "copy";
      }}
      onDragLeave={(event) => {
        if (!hasFiles(event)) return;
        setDragDepth((depth) => Math.max(0, depth - 1));
      }}
      onDrop={(event) => {
        if (!hasFiles(event)) return;
        event.preventDefault();
        setDragDepth(0);
        deliver(event.dataTransfer.files);
      }}
      onPaste={(event: ClipboardEvent) => {
        if (event.clipboardData.files.length === 0) return;
        event.preventDefault();
        deliver(event.clipboardData.files);
      }}
    >
      <UploadIcon
        aria-hidden
        className={cn(compact ? "size-4" : "size-5", dragging ? "text-primary" : "text-muted-foreground")}
      />
      <p className="text-sm text-muted-foreground">
        {dragging ? "Solte para enviar" : "Arraste arquivos para cá ou"}
      </p>
      <Button
        type="button"
        size="sm"
        variant="outline"
        disabled={disabled}
        aria-describedby={hint ? hintId : undefined}
        onClick={() => input.current?.click()}
      >
        {label}
      </Button>
      {hint ? (
        <p id={hintId} className={cn("text-xs text-muted-foreground", compact && "basis-full")}>
          {hint}
        </p>
      ) : null}
      <input
        ref={input}
        type="file"
        className="sr-only"
        tabIndex={-1}
        aria-hidden
        accept={accept}
        multiple={multiple}
        disabled={disabled}
        onChange={(event) => {
          deliver(event.target.files);
          // Escolher o mesmo arquivo de novo (depois de um erro) precisa disparar outra vez.
          event.target.value = "";
        }}
      />
    </div>
  );
}
