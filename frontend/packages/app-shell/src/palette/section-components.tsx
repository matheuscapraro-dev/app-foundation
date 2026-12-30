// As seções prontas da paleta (os componentes); quem monta a lista é `palette/sections`.
import { useRouter } from "@tanstack/react-router";
import {
  BookOpenIcon,
  BugIcon,
  CircleHelpIcon,
  LightbulbIcon,
  LogOutIcon,
  MessageCircleQuestionIcon,
} from "lucide-react";
import { CommandGroup, CommandItem, CommandShortcut } from "@foundation/ui/components/command";
import { useHelpIndex } from "@foundation/app-shell/help/content";
import { KIND_LABELS } from "@foundation/app-shell/help/model";
import { openHelp, type HelpArticleId } from "@foundation/app-shell/help/store";
import { useLogout } from "@foundation/app-shell/identity/queries";
import { useMe } from "@foundation/app-shell/identity/session";
import { visibleTo, type Navigation } from "@foundation/app-shell/layout/navigation";
import {
  openAfterOverlaysClose,
  useReportEntry,
  type ReportEntryKind,
} from "@foundation/app-shell/lib/report-entry";

/** "Ir para": os destinos do menu que a pessoa vê. */
export function GoToSection({ navigation, close }: { navigation: Navigation; close: () => void }) {
  const me = useMe();
  const router = useRouter();

  return (
    <CommandGroup heading="Ir para">
      {visibleTo([...navigation.main, ...navigation.secondary], me.permissions).map((item) => (
        <CommandItem
          key={item.to}
          value={item.title}
          onSelect={() => {
            close();
            void router.navigate({ href: item.to });
          }}
        >
          <item.icon />
          {item.title}
        </CommandItem>
      ))}
    </CommandGroup>
  );
}

// O Reportar pela paleta: um item por tipo, com as palavras que a pessoa digitaria para achar.
const REPORT_ITEMS: { kind: ReportEntryKind; label: string; words: string; Icon: typeof BugIcon }[] = [
  {
    kind: "Problem",
    label: "Reportar um bug",
    words: "problema erro defeito quebrou não funciona",
    Icon: BugIcon,
  },
  {
    kind: "Suggestion",
    label: "Sugerir uma melhoria",
    words: "sugestão ideia funcionalidade nova feature pedido",
    Icon: LightbulbIcon,
  },
  {
    kind: "Question",
    label: "Mandar uma dúvida",
    words: "pergunta suporte como faço",
    Icon: MessageCircleQuestionIcon,
  },
];

/**
 * A ajuda: "Abrir a ajuda" sempre, o Reportar (nos apps com o botão: problema, sugestão e dúvida) e, com algo
 * digitado, os artigos que casam (pelo título, pelas
 * palavras-chave e pelo resumo). Sem nada digitado, os artigos não aparecem: a paleta continua curta.
 * Precisa do `HelpContentContext`.
 */
export function HelpSection({ close, search }: { close: () => void; search: string }) {
  const typed = search.trim().length >= 2;
  const index = useHelpIndex(typed);
  const entries = typed ? index.entries : [];
  const report = useReportEntry();

  return (
    <CommandGroup heading="Ajuda">
      <CommandItem
        value="Abrir a ajuda dúvida como usar tutorial"
        onSelect={() => {
          close();
          openHelp();
        }}
      >
        <CircleHelpIcon />
        Abrir a ajuda
      </CommandItem>
      {report
        ? REPORT_ITEMS.map(({ kind, label, words, Icon }) => (
            <CommandItem
              key={kind}
              value={`${label} ${words} reportar feedback`}
              onSelect={() => {
                close();
                // A paleta sai da tela antes: o print mostra a tela como a pessoa a via.
                openAfterOverlaysClose(() => report(kind));
              }}
            >
              <Icon />
              {label}
            </CommandItem>
          ))
        : null}
      {entries.map((entry) => (
        <CommandItem
          key={entry.id}
          value={`${KIND_LABELS[entry.kind]} ${entry.title} ${entry.keywords.join(" ")} ${entry.summary}`}
          onSelect={() => {
            close();
            openHelp(entry.id as HelpArticleId);
          }}
        >
          <BookOpenIcon />
          <span className="truncate">{entry.title}</span>
          <CommandShortcut className="shrink-0 tracking-normal">{KIND_LABELS[entry.kind]}</CommandShortcut>
        </CommandItem>
      ))}
    </CommandGroup>
  );
}

export function AccountSection({ close }: { close: () => void }) {
  const logout = useLogout();

  return (
    <CommandGroup heading="Conta">
      <CommandItem
        value="Sair logout"
        onSelect={() => {
          close();
          logout.mutate();
        }}
      >
        <LogOutIcon />
        Sair
      </CommandItem>
    </CommandGroup>
  );
}
