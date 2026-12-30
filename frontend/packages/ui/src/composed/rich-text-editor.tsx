import { Placeholder } from "@tiptap/extensions";
import { EditorContent, useEditor, useEditorState, type Editor } from "@tiptap/react";
import StarterKit from "@tiptap/starter-kit";
import {
  BoldIcon,
  ItalicIcon,
  LinkIcon,
  ListIcon,
  ListOrderedIcon,
  QuoteIcon,
  UnderlineIcon,
  UnlinkIcon,
} from "lucide-react";
import { useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { Button } from "@foundation/ui/components/button";
import { Input } from "@foundation/ui/components/input";
import { Popover, PopoverContent, PopoverTrigger } from "@foundation/ui/components/popover";
import { Hint } from "@foundation/ui/composed/hint";
import { cn } from "@foundation/ui/lib/utils";

export type RichTextEditorProps = {
  /** O texto em HTML. Só é lido ao montar e quando muda por fora (ex.: um rascunho restaurado). */
  value: string;
  onChange: (html: string) => void;
  /** O nome do campo para o leitor de tela. */
  label: string;
  placeholder?: string;
  /** Ctrl/Cmd+Enter: o atalho de enviar. */
  onSubmit?: () => void;
  autoFocus?: boolean;
  disabled?: boolean;
  /** Ações extras no fim da barra de formatação (anexar, por exemplo). */
  toolbarEnd?: ReactNode;
  className?: string;
};

/**
 * Um campo de texto com formatação leve, o que todo programa de e-mail tem: negrito, itálico,
 * sublinhado, listas, citação e link. Sem cores, fontes ou tabelas (quebram nos programas de quem
 * recebe). Devolve HTML; quem usa limpa do lado do servidor. A barra é um `toolbar` de verdade: Tab
 * entra nela uma vez e as setas andam entre os botões.
 */
export function RichTextEditor({
  value,
  onChange,
  label,
  placeholder,
  onSubmit,
  autoFocus = false,
  disabled = false,
  toolbarEnd,
  className,
}: RichTextEditorProps) {
  // O atalho lê sempre o envio mais recente (o editor guarda as opções de quando nasceu).
  const submit = useRef(onSubmit);
  useEffect(() => {
    submit.current = onSubmit;
  });

  const editor = useEditor({
    extensions: [
      StarterKit.configure({
        heading: false,
        code: false,
        codeBlock: false,
        horizontalRule: false,
        strike: false,
        link: { openOnClick: false, autolink: true, defaultProtocol: "https" },
      }),
      Placeholder.configure({ placeholder: placeholder ?? "" }),
    ],
    content: value,
    editable: !disabled,
    autofocus: autoFocus ? "start" : false,
    editorProps: {
      attributes: {
        "aria-label": label,
        "aria-multiline": "true",
        role: "textbox",
        class:
          // `text-base` no celular: com fonte menor que 16px o iOS dá zoom na tela ao focar o editor.
          "min-h-32 px-3 py-2 text-base leading-relaxed outline-none md:text-sm [&_a]:text-primary [&_a]:underline [&_blockquote]:border-l-2 [&_blockquote]:pl-3 [&_blockquote]:text-muted-foreground [&_ol]:list-decimal [&_ol]:pl-6 [&_p]:my-1 [&_ul]:list-disc [&_ul]:pl-6 [&_p.is-editor-empty:first-child]:before:pointer-events-none [&_p.is-editor-empty:first-child]:before:float-left [&_p.is-editor-empty:first-child]:before:h-0 [&_p.is-editor-empty:first-child]:before:text-muted-foreground [&_p.is-editor-empty:first-child]:before:content-[attr(data-placeholder)]",
      },
      handleKeyDown: (_view, event) => {
        if (event.key === "Enter" && (event.ctrlKey || event.metaKey) && submit.current) {
          event.preventDefault();
          submit.current();
          return true;
        }
        return false;
      },
    },
    onUpdate: ({ editor: current }) => onChange(current.isEmpty ? "" : current.getHTML()),
  });

  // Valor trocado por fora (rascunho restaurado, assinatura): o editor acompanha sem perder o foco à toa.
  useEffect(() => {
    if (editor && !editor.isDestroyed && value !== (editor.isEmpty ? "" : editor.getHTML())) {
      editor.commands.setContent(value, { emitUpdate: false });
    }
  }, [editor, value]);

  useEffect(() => {
    if (editor && !editor.isDestroyed) editor.setEditable(!disabled);
  }, [editor, disabled]);

  return (
    <div
      className={cn(
        "grid rounded-md border bg-background focus-within:border-ring focus-within:ring-3 focus-within:ring-ring/50",
        disabled && "opacity-60",
        className,
      )}
    >
      {editor ? <Toolbar editor={editor} end={toolbarEnd} disabled={disabled} /> : null}
      <EditorContent editor={editor} className="max-h-[50dvh] min-h-32 overflow-y-auto" />
    </div>
  );
}

function Toolbar({ editor, end, disabled }: { editor: Editor; end?: ReactNode; disabled: boolean }) {
  const state = useEditorState({
    editor,
    selector: ({ editor: current }) => ({
      bold: current.isActive("bold"),
      italic: current.isActive("italic"),
      underline: current.isActive("underline"),
      bullet: current.isActive("bulletList"),
      ordered: current.isActive("orderedList"),
      quote: current.isActive("blockquote"),
      link: current.isActive("link"),
    }),
  });

  const tools = [
    {
      label: "Negrito",
      shortcut: "Ctrl+B",
      icon: BoldIcon,
      active: state.bold,
      run: () => editor.chain().focus().toggleBold().run(),
    },
    {
      label: "Itálico",
      shortcut: "Ctrl+I",
      icon: ItalicIcon,
      active: state.italic,
      run: () => editor.chain().focus().toggleItalic().run(),
    },
    {
      label: "Sublinhado",
      shortcut: "Ctrl+U",
      icon: UnderlineIcon,
      active: state.underline,
      run: () => editor.chain().focus().toggleUnderline().run(),
    },
    {
      label: "Lista",
      icon: ListIcon,
      active: state.bullet,
      run: () => editor.chain().focus().toggleBulletList().run(),
    },
    {
      label: "Lista numerada",
      icon: ListOrderedIcon,
      active: state.ordered,
      run: () => editor.chain().focus().toggleOrderedList().run(),
    },
    {
      label: "Citação",
      icon: QuoteIcon,
      active: state.quote,
      run: () => editor.chain().focus().toggleBlockquote().run(),
    },
  ];

  // As setas andam entre os botões da barra (o padrão de toolbar do WAI-ARIA).
  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.key !== "ArrowRight" && event.key !== "ArrowLeft") return;
    const buttons = [...event.currentTarget.querySelectorAll<HTMLButtonElement>("button:not(:disabled)")];
    const index = buttons.indexOf(document.activeElement as HTMLButtonElement);
    if (index < 0) return;
    event.preventDefault();
    const next = buttons[(index + (event.key === "ArrowRight" ? 1 : -1) + buttons.length) % buttons.length];
    next?.focus();
  };

  return (
    <div
      role="toolbar"
      aria-label="Formatação"
      onKeyDown={onKeyDown}
      className="flex flex-wrap items-center gap-0.5 border-b px-1 py-1"
    >
      {tools.map((tool) => (
        <Hint key={tool.label} label={tool.shortcut ? `${tool.label} (${tool.shortcut})` : tool.label}>
          <Button
            type="button"
            variant={tool.active ? "secondary" : "ghost"}
            size="icon-sm"
            aria-label={tool.label}
            aria-pressed={tool.active}
            disabled={disabled}
            onClick={tool.run}
            className="pointer-coarse:size-10"
          >
            <tool.icon />
          </Button>
        </Hint>
      ))}
      <LinkTool editor={editor} active={state.link} disabled={disabled} />
      {end ? <span className="ml-auto flex items-center gap-0.5">{end}</span> : null}
    </div>
  );
}

/** O link: um campo pequeno ao lado do botão (nada de janela do navegador). */
function LinkTool({ editor, active, disabled }: { editor: Editor; active: boolean; disabled: boolean }) {
  const [open, setOpen] = useState(false);
  const [href, setHref] = useState("");
  const inputId = useId();

  const apply = () => {
    const url = href.trim();
    if (url) {
      editor
        .chain()
        .focus()
        .extendMarkRange("link")
        .setLink({ href: /^[a-z]+:/i.test(url) ? url : `https://${url}` })
        .run();
    } else {
      editor.chain().focus().extendMarkRange("link").unsetLink().run();
    }
    setOpen(false);
  };

  return (
    <Popover
      open={open}
      onOpenChange={(next) => {
        setOpen(next);
        if (next) setHref(String(editor.getAttributes("link").href ?? ""));
      }}
    >
      <Hint label="Link">
        <PopoverTrigger
          render={
            <Button
              type="button"
              variant={active ? "secondary" : "ghost"}
              size="icon-sm"
              aria-label="Link"
              aria-pressed={active}
              disabled={disabled}
              className="pointer-coarse:size-10"
            />
          }
        >
          <LinkIcon />
        </PopoverTrigger>
      </Hint>
      <PopoverContent align="start" className="grid w-72 gap-2 p-3">
        <label htmlFor={inputId} className="text-sm font-medium">
          Endereço do link
        </label>
        <Input
          id={inputId}
          value={href}
          placeholder="https://"
          autoFocus
          onChange={(event) => setHref(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === "Enter") {
              event.preventDefault();
              apply();
            }
          }}
        />
        <div className="flex justify-end gap-2">
          {active ? (
            <Button
              type="button"
              variant="ghost"
              size="sm"
              onClick={() => {
                editor.chain().focus().extendMarkRange("link").unsetLink().run();
                setOpen(false);
              }}
            >
              <UnlinkIcon data-icon="inline-start" />
              Tirar link
            </Button>
          ) : null}
          <Button type="button" size="sm" onClick={apply}>
            Aplicar
          </Button>
        </div>
      </PopoverContent>
    </Popover>
  );
}
