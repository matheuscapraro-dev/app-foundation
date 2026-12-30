import { WifiOffIcon } from "lucide-react";
import { Badge } from "@foundation/ui/components/badge";
import { Tooltip, TooltipContent, TooltipTrigger } from "@foundation/ui/components/tooltip";
import { useStreamState } from "@foundation/app-shell/stream/context";

/**
 * Aviso discreto de que as atualizações em tempo real pararam. Só aparece depois de alguns
 * segundos sem conexão e some sozinho quando ela volta; a tela continua funcionando normalmente.
 */
export function StreamStatus() {
  const offline = useStreamState((state) => state.offline);

  if (!offline) {
    return null;
  }

  return (
    <Tooltip>
      <TooltipTrigger
        render={
          <Badge variant="outline" role="status" className="gap-1.5 text-warning" tabIndex={0}>
            <WifiOffIcon aria-hidden="true" />
            <span className="hidden sm:inline">Reconectando…</span>
            <span className="sr-only sm:hidden">Reconectando</span>
          </Badge>
        }
      />
      <TooltipContent side="bottom" className="max-w-64">
        Sem atualização em tempo real no momento. O que você fizer continua sendo salvo; as novidades de
        outras pessoas aparecem assim que a conexão voltar.
      </TooltipContent>
    </Tooltip>
  );
}
