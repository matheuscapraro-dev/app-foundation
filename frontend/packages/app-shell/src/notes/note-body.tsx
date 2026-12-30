import { cn } from "@foundation/ui/lib/utils";
import type { MentionPerson } from "@foundation/ui/lib/mentions";
import { useMe } from "@foundation/app-shell/identity/session";
import { noteSegments, REMOVED_PERSON } from "@foundation/app-shell/notes/mentions";

/**
 * O texto de uma nota, com cada menção como um selo "@Nome". A menção a quem está vendo se destaca:
 * é o que a pessoa procura ao chegar pelo aviso.
 */
export function NoteBody({
  body,
  mentions,
  className,
}: {
  body: string;
  mentions: readonly MentionPerson[];
  className?: string;
}) {
  const me = useMe();

  return (
    <p className={cn("text-sm break-words whitespace-pre-wrap", className)}>
      {noteSegments(body, mentions).map((segment, index) =>
        segment.kind === "text" ? (
          segment.text
        ) : (
          <span
            key={index}
            className={cn(
              "rounded px-0.5 font-medium",
              segment.name === null
                ? "text-muted-foreground"
                : segment.id === me.id.toLowerCase()
                  ? "bg-primary text-primary-foreground"
                  : "bg-primary/10 text-primary",
            )}
          >
            @{segment.name ?? REMOVED_PERSON}
          </span>
        ),
      )}
    </p>
  );
}
