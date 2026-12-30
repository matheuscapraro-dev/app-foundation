// Uma lista de campos iguais que a pessoa aumenta e diminui (os telefones de alguém, os e-mails).
// É só a moldura: cada linha é desenhada por quem usa, com o campo do formulário dele, e o primeiro
// item não sai (é o principal).
import { PlusIcon, XIcon } from "lucide-react";
import type { ReactNode } from "react";
import { Button } from "@foundation/ui/components/button";

type ListFieldProps = {
  /** Quantas linhas há agora. */
  count: number;
  /** Até quantas linhas cabem; chegando lá, o botão de pôr outra some. */
  max: number;
  /** Desenha a linha `index` (o campo do formulário, com rótulo e erro). */
  renderItem: (index: number) => ReactNode;
  onAdd: () => void;
  onRemove: (index: number) => void;
  /** O texto do botão de pôr outra ("Outro telefone"). */
  addLabel: string;
  /** O nome acessível do botão de tirar a linha `index` ("Tirar o telefone 2"). */
  removeLabel: (index: number) => string;
};

export function ListField({
  count,
  max,
  renderItem,
  onAdd,
  onRemove,
  addLabel,
  removeLabel,
}: ListFieldProps) {
  return (
    <div className="grid gap-2">
      {Array.from({ length: count }, (_, index) => (
        <div key={index} className="flex items-start gap-2">
          <div className="min-w-0 flex-1">{renderItem(index)}</div>
          {index > 0 ? (
            <Button
              type="button"
              variant="ghost"
              size="icon"
              className="mt-6"
              aria-label={removeLabel(index)}
              onClick={() => onRemove(index)}
            >
              <XIcon />
            </Button>
          ) : null}
        </div>
      ))}
      {count < max ? (
        <Button type="button" variant="ghost" size="sm" className="justify-self-start" onClick={onAdd}>
          <PlusIcon data-icon="inline-start" />
          {addLabel}
        </Button>
      ) : null}
    </div>
  );
}
