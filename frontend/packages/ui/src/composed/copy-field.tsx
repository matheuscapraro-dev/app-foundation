import { CopyButton } from "@foundation/ui/composed/copy-button";
import { Hint } from "@foundation/ui/composed/hint";

type CopyFieldProps = {
  label: string;
  value: string;
  /** Quanto tempo o botão mostra "copiado" antes de voltar. */
  feedbackMs?: number;
};

/**
 * Um valor para a pessoa copiar e colar em outro sistema (um endereço, um token de verificação):
 * mostrado inteiro, em fonte de código, com um botão que copia e confirma.
 */
export function CopyField({ label, value, feedbackMs }: CopyFieldProps) {
  return (
    <div className="grid gap-1">
      <span className="text-xs font-medium text-muted-foreground">{label}</span>
      <div className="flex items-center gap-2 rounded-md border bg-muted/40 py-1 pr-1 pl-3">
        <Hint label={value}>
          <code className="min-w-0 flex-1 truncate font-mono text-xs select-all">{value}</code>
        </Hint>
        <CopyButton label={label} value={value} feedbackMs={feedbackMs} />
      </div>
    </div>
  );
}
