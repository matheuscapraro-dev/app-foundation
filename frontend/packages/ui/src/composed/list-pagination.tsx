import { ChevronLeftIcon, ChevronRightIcon } from "lucide-react";
import { Button } from "@foundation/ui/components/button";

const numberFormat = new Intl.NumberFormat("pt-BR");

type ListPaginationProps = {
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  onPageChange: (page: number) => void;
  /** Trava os botões enquanto a próxima página carrega. */
  disabled?: boolean;
  /** Nome da lista para leitores de tela, ex.: "Paginação dos contatos". */
  label: string;
};

/** Rodapé de lista paginada: "1–25 de 137" e os botões de página anterior e próxima. */
export function ListPagination({
  page,
  pageSize,
  totalCount,
  totalPages,
  onPageChange,
  disabled = false,
  label,
}: ListPaginationProps) {
  const first = (page - 1) * pageSize + 1;
  const last = Math.min(page * pageSize, totalCount);

  return (
    // Em tela estreita o total e os botões quebram de linha em vez de sair pela borda; abaixo de
    // `sm` os botões ficam só com a seta (o nome continua para leitores de tela).
    <nav className="flex flex-wrap items-center justify-between gap-x-3 gap-y-2" aria-label={label}>
      <p className="min-w-0 text-sm text-muted-foreground tabular-nums">
        {numberFormat.format(first)}–{numberFormat.format(last)} de {numberFormat.format(totalCount)}
      </p>
      {totalPages > 1 ? (
        <div className="flex items-center gap-2">
          <Button
            variant="outline"
            size="sm"
            disabled={disabled || page <= 1}
            onClick={() => onPageChange(page - 1)}
          >
            <ChevronLeftIcon data-icon="inline-start" />
            <span className="max-sm:sr-only">Anterior</span>
          </Button>
          <Button
            variant="outline"
            size="sm"
            disabled={disabled || page >= totalPages}
            onClick={() => onPageChange(page + 1)}
          >
            <span className="max-sm:sr-only">Próxima</span>
            <ChevronRightIcon data-icon="inline-end" />
          </Button>
        </div>
      ) : null}
    </nav>
  );
}
