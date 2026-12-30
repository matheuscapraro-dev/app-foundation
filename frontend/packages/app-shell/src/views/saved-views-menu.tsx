import { useQuery } from "@tanstack/react-query";
import {
  BookmarkIcon,
  BookmarkPlusIcon,
  CheckIcon,
  ChevronDownIcon,
  LightbulbIcon,
  RefreshCwIcon,
  Trash2Icon,
  Undo2Icon,
  UsersIcon,
} from "lucide-react";
import { useState } from "react";
import { Button } from "@foundation/ui/components/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuGroup,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@foundation/ui/components/dropdown-menu";
import { lazyOverlay } from "@foundation/app-shell/components/lazy-overlay";
import { notifySuccess } from "@foundation/app-shell/lib/notify";
import {
  savedViewsOptions,
  useRemoveSavedView,
  useUpdateSavedView,
  type SavedView,
} from "@foundation/app-shell/views/api";
import { suggestionView, type ApplicableView, type ViewSuggestion } from "@foundation/app-shell/views/model";

const SaveViewDialog = lazyOverlay(() =>
  import("@foundation/app-shell/views/save-view-dialog").then((module) => module.SaveViewDialog),
);

type SavedViewsMenuProps = {
  /** A lista do app com visões (`tasks`), como a API conhece. */
  board: string;
  /** A visão aplicada agora, se veio de uma (da URL). */
  activeId?: string;
  /** Os filtros de agora, como a visão guarda. */
  currentQuery: string;
  /**
   * O que uma visão salva guarda, escrito do mesmo jeito que `currentQuery`. Com ele o menu sabe se os filtros mudaram
   * desde que ela foi aplicada: avisa no botão e oferece voltar.
   */
  normalize?: (view: ApplicableView) => string;
  /** Pode criar e mudar visões da equipe. */
  canShare: boolean;
  /** Aplica uma visão, salva ou pronta (troca a URL pelos parâmetros dela). */
  onApply: (view: ApplicableView) => void;
  /** As visões prontas da lista, para os recortes de todo dia. */
  suggestions?: readonly ViewSuggestion[];
};

/**
 * As visões salvas da lista: as da equipe e as da pessoa, para aplicar com um clique; e salvar os
 * filtros de agora como visão, ou atualizar a visão aplicada com eles.
 */
export function SavedViewsMenu({
  board,
  activeId,
  currentQuery,
  normalize,
  canShare,
  onApply,
  suggestions = [],
}: SavedViewsMenuProps) {
  const views = useQuery(savedViewsOptions(board));
  const update = useUpdateSavedView();
  const remove = useRemoveSavedView();
  const [saving, setSaving] = useState(false);
  const active = views.data?.find((view) => view.id === activeId);
  const changed = active !== undefined && normalize !== undefined && normalize(active) !== currentQuery;
  const team = views.data?.filter((view) => view.shared) ?? [];
  const mine = views.data?.filter((view) => !view.shared) ?? [];
  const canChangeActive = active ? (active.shared ? canShare : active.mine) : false;
  const ready = suggestions.map(suggestionView);
  const activeName = active?.name ?? ready.find((view) => view.id === activeId)?.name;

  const item = (view: SavedView) => (
    <DropdownMenuItem key={view.id} onClick={() => onApply(view)}>
      {view.shared ? <UsersIcon /> : <BookmarkIcon />}
      <span className="truncate">{view.name}</span>
      {view.id === activeId ? <ActiveMark /> : null}
    </DropdownMenuItem>
  );

  return (
    <>
      <DropdownMenu>
        <DropdownMenuTrigger render={<Button variant="outline" data-help="board.views" />}>
          <BookmarkIcon data-icon="inline-start" />
          <span className="max-w-40 truncate">{activeName ?? "Visões"}</span>
          {changed ? <span className="text-xs text-muted-foreground">alterada</span> : null}
          <ChevronDownIcon data-icon="inline-end" />
        </DropdownMenuTrigger>
        <DropdownMenuContent align="end" className="min-w-60">
          {team.length > 0 ? (
            <DropdownMenuGroup>
              <DropdownMenuLabel>Da equipe</DropdownMenuLabel>
              {team.map(item)}
            </DropdownMenuGroup>
          ) : null}
          {mine.length > 0 ? (
            <DropdownMenuGroup>
              <DropdownMenuLabel>Minhas</DropdownMenuLabel>
              {mine.map(item)}
            </DropdownMenuGroup>
          ) : null}
          {views.data && views.data.length === 0 ? (
            <p className="px-2 py-1.5 text-sm text-muted-foreground">Nenhuma visão salva ainda.</p>
          ) : null}
          {ready.length > 0 ? (
            <>
              <DropdownMenuSeparator />
              <DropdownMenuGroup>
                <DropdownMenuLabel>Prontas</DropdownMenuLabel>
                {ready.map((view) => (
                  <DropdownMenuItem key={view.id} onClick={() => onApply(view)}>
                    <LightbulbIcon />
                    <span className="truncate">{view.name}</span>
                    {view.id === activeId ? <ActiveMark /> : null}
                  </DropdownMenuItem>
                ))}
              </DropdownMenuGroup>
            </>
          ) : null}
          <DropdownMenuSeparator />
          <DropdownMenuGroup>
            <DropdownMenuItem onClick={() => setSaving(true)} onPointerEnter={SaveViewDialog.preload}>
              <BookmarkPlusIcon />
              Salvar visão…
            </DropdownMenuItem>
            {active && changed ? (
              <DropdownMenuItem onClick={() => onApply(active)}>
                <Undo2Icon />
                Voltar a “{active.name}” como foi salva
              </DropdownMenuItem>
            ) : null}
            {active && canChangeActive ? (
              <>
                {/* Sem nada mudado não há o que atualizar. */}
                {changed || !normalize ? (
                  <DropdownMenuItem
                    onClick={() =>
                      update.mutate(
                        { id: active.id, name: active.name, query: currentQuery },
                        { onSuccess: () => notifySuccess(`Visão ${active.name} atualizada.`) },
                      )
                    }
                  >
                    <RefreshCwIcon />
                    Atualizar “{active.name}” com os filtros de agora
                  </DropdownMenuItem>
                ) : null}
                <DropdownMenuItem
                  variant="destructive"
                  onClick={() =>
                    remove.mutate(active.id, {
                      onSuccess: () => notifySuccess(`Visão ${active.name} excluída.`),
                    })
                  }
                >
                  <Trash2Icon />
                  Excluir “{active.name}”
                </DropdownMenuItem>
              </>
            ) : null}
          </DropdownMenuGroup>
        </DropdownMenuContent>
      </DropdownMenu>

      <SaveViewDialog
        open={saving}
        board={board}
        query={currentQuery}
        canShare={canShare}
        onClose={() => setSaving(false)}
        onSaved={onApply}
      />
    </>
  );
}

/** A visão aplicada agora, na lista. */
function ActiveMark() {
  return (
    <>
      <CheckIcon className="ml-auto" aria-hidden="true" />
      <span className="sr-only">(aplicada)</span>
    </>
  );
}
