import { useRef, type ComponentProps, type ReactNode } from "react";
import { Button } from "@foundation/ui/components/button";

type FilePickerButtonProps = Omit<ComponentProps<typeof Button>, "onClick" | "children"> & {
  /** Os arquivos escolhidos (nunca vazio). */
  onFiles: (files: File[]) => void;
  /** O atributo `accept` do seletor (extensões e tipos). */
  accept?: string;
  multiple?: boolean;
  /** O nome do seletor para o leitor de tela (e para as provas acharem o campo). */
  inputLabel?: string;
  children: ReactNode;
};

/**
 * Um botão que abre o seletor de arquivos do sistema: o caminho de quem não arrasta (teclado, toque)
 * ao lado de uma área que aceita arquivos soltos. O campo fica escondido e é limpo depois de cada
 * escolha, para escolher o mesmo arquivo de novo funcionar.
 */
export function FilePickerButton({
  onFiles,
  accept,
  multiple = true,
  inputLabel,
  disabled,
  children,
  ...button
}: FilePickerButtonProps) {
  const input = useRef<HTMLInputElement>(null);

  return (
    <>
      <Button type="button" disabled={disabled} onClick={() => input.current?.click()} {...button}>
        {children}
      </Button>
      <input
        ref={input}
        type="file"
        hidden
        accept={accept}
        multiple={multiple}
        disabled={disabled}
        aria-label={inputLabel}
        onChange={(event) => {
          const files = Array.from(event.target.files ?? []);
          event.target.value = "";
          if (files.length > 0) onFiles(files);
        }}
      />
    </>
  );
}
