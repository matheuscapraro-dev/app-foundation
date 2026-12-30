import { lazy, Suspense } from "react";

// Só quem está sozinho na equipe vê, e só ao digitar "@": não pesa na página do registro.
const Notice = lazy(() =>
  import("./no-one-to-mention-notice").then((module) => ({ default: module.NoOneToMentionNotice })),
);

/** O que o "@" diz quando não há a quem marcar. */
export function NoOneToMention() {
  return (
    <Suspense fallback={<p className="text-muted-foreground">Ainda não há ninguém para marcar.</p>}>
      <Notice />
    </Suspense>
  );
}
