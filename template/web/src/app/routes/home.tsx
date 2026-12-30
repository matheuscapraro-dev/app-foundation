import { SparklesIcon } from "lucide-react";
import {
  Empty,
  EmptyDescription,
  EmptyHeader,
  EmptyMedia,
  EmptyTitle,
} from "@foundation/ui/components/empty";
import { Page, PageHeader } from "@foundation/ui/composed/page";
import { SetupCard } from "@foundation/app-shell/help/setup-card";
import { useMe } from "@foundation/app-shell/identity/session";
import { firstName } from "@/lib/format";

/**
 * O início do app. Ainda não há o que mostrar: o primeiro módulo entra aqui com o resumo dele
 * (e no menu, em features/navigation/model.ts).
 */
export function HomePage() {
  const me = useMe();

  return (
    <Page>
      <PageHeader
        title={`Olá, ${firstName(me.name)}`}
        description={`Este é o início de ${me.tenant.name}.`}
      />
      {/* Some sozinho quando tudo está pronto ou quando a pessoa fecha. */}
      <SetupCard />
      <Empty className="border">
        <EmptyHeader>
          <EmptyMedia variant="icon">
            <SparklesIcon />
          </EmptyMedia>
          <EmptyTitle>Tudo pronto para começar</EmptyTitle>
          <EmptyDescription>
            A equipe já pode entrar. As funcionalidades do app aparecem aqui conforme forem chegando.
          </EmptyDescription>
        </EmptyHeader>
      </Empty>
    </Page>
  );
}
