import type { PdfOutlineItem } from "@foundation/ui/hooks/use-pdf-document";
import { cn } from "@foundation/ui/lib/utils";

type PdfOutlineProps = {
  items: PdfOutlineItem[];
  onSelect: (item: PdfOutlineItem) => void;
  className?: string;
};

/** O sumário do PDF (os marcadores que o autor pôs no arquivo): cada título leva ao seu ponto do documento. */
export function PdfOutline({ items, onSelect, className }: PdfOutlineProps) {
  return (
    <nav aria-label="Sumário" className={cn("overflow-y-auto overscroll-contain p-2", className)}>
      <OutlineList items={items} onSelect={onSelect} depth={0} />
    </nav>
  );
}

function OutlineList({
  items,
  onSelect,
  depth,
}: {
  items: PdfOutlineItem[];
  onSelect: (item: PdfOutlineItem) => void;
  depth: number;
}) {
  return (
    <ul className="flex flex-col gap-0.5">
      {items.map((item, index) => (
        // O sumário não muda depois de aberto, e títulos se repetem: a posição é a chave.
        <li key={index}>
          <button
            type="button"
            onClick={() => onSelect(item)}
            title={item.title}
            style={{ paddingInlineStart: `${0.5 + Math.min(depth, 4) * 0.75}rem` }}
            className={cn(
              "w-full rounded-md py-1.5 pr-2 text-left text-sm leading-snug text-foreground/90 outline-none",
              "hover:bg-accent hover:text-accent-foreground focus-visible:ring-3 focus-visible:ring-ring/50",
              depth === 0 && "font-medium",
            )}
          >
            <span className="line-clamp-2">{item.title || "Sem título"}</span>
          </button>
          {item.items.length > 0 ? (
            <OutlineList items={item.items} onSelect={onSelect} depth={depth + 1} />
          ) : null}
        </li>
      ))}
    </ul>
  );
}
