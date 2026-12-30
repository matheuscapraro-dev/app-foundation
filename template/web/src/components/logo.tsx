import { cn } from "@foundation/ui/lib/utils";
import { brand, foundationMark, SOFT_STROKE_OPACITY, type PaletteMark } from "@/lib/brand";

/**
 * Símbolo da marca, desenhado a partir de `lib/brand`. Usa a cor primária do tema, então acompanha
 * claro/escuro. Com a paleta Foundation escolhida (`data-theme` no <html>), o CSS mostra o símbolo dela
 * no lugar: sem depender das preferências e sem piscar na carga.
 */
export function LogoMark({ className }: { className?: string }) {
  return (
    <>
      <ProductMark className={cn("in-data-[theme=foundation]:hidden", className)} />
      <PaletteMarkIcon
        mark={foundationMark}
        className={cn("hidden in-data-[theme=foundation]:flex", className)}
      />
    </>
  );
}

function ProductMark({ className }: { className?: string }) {
  const { size, strokeWidth, strokes } = brand.mark;

  return (
    <span
      aria-hidden="true"
      className={cn(
        "flex size-8 shrink-0 items-center justify-center rounded-lg bg-linear-to-br from-primary to-primary/70 text-primary-foreground shadow-sm ring-1 ring-foreground/10 ring-inset",
        className,
      )}
    >
      <svg viewBox={`0 0 ${size} ${size}`} fill="none" className="size-4.5">
        {strokes.map((stroke) => (
          <path
            key={stroke.d}
            d={stroke.d}
            stroke="currentColor"
            strokeOpacity={stroke.soft ? SOFT_STROKE_OPACITY : undefined}
            strokeWidth={strokeWidth}
            strokeLinecap="round"
          />
        ))}
      </svg>
    </span>
  );
}

/** O símbolo de uma paleta, na cor de destaque da barra lateral (o laranja oficial, na Foundation). */
function PaletteMarkIcon({ mark, className }: { mark: PaletteMark; className?: string }) {
  const { ring } = mark;

  return (
    <span
      aria-hidden="true"
      className={cn("size-8 shrink-0 items-center justify-center text-sidebar-primary", className)}
    >
      {/* O botão da barra lateral encolhe todo ícone para 16 px; o símbolo ocupa o espaço inteiro. */}
      <svg viewBox={mark.viewBox} className="size-full!">
        <circle
          cx={ring.cx}
          cy={ring.cy}
          r={ring.r}
          fill="none"
          stroke="currentColor"
          strokeWidth={ring.strokeWidth}
        />
        <path d={mark.d} fill="currentColor" fillRule="evenodd" />
      </svg>
    </span>
  );
}

/** O símbolo com o nome do produto ao lado. */
export function Logo({ className }: { className?: string }) {
  return (
    <span className={cn("flex items-center gap-2 font-semibold tracking-tight", className)}>
      <LogoMark />
      {brand.name}
    </span>
  );
}
