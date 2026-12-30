import { useQuery } from "@tanstack/react-query";
import { useEffect } from "react";
import { teamOptions } from "@foundation/app-shell/identity/queries";
import { leaveRecord, presenceOptions } from "@foundation/app-shell/presence/api";

type RecordPresenceProps = {
  /** O tipo e o id do registro, os mesmos da auditoria. */
  type: string;
  id: string;
};

const MAX_NAMES = 2;

/**
 * "Bia também está aqui": quem mais da equipe está com este registro aberto agora, para duas pessoas não
 * mexerem na mesma coisa sem saber. Sem ninguém, não ocupa lugar. Ponha no cabeçalho do registro, ao lado
 * da auditoria.
 */
export function RecordPresence({ type, id }: RecordPresenceProps) {
  const presence = useQuery(presenceOptions(type, id));
  const people = presence.data?.people ?? [];
  const team = useQuery({ ...teamOptions, enabled: people.length > 0, meta: { silent: true } });

  useEffect(() => () => leaveRecord(type, id), [type, id]);

  const names = people.map(
    (person) => team.data?.find((member) => member.id === person.userId)?.name ?? "Alguém da equipe",
  );
  const waitingForNames = people.length > 0 && team.isPending;

  // A área existe sempre, para o leitor de tela anunciar quem chega.
  return (
    <span role="status" className="contents">
      {people.length > 0 && !waitingForNames ? (
        <span
          title={names.join(", ")}
          className="inline-flex max-w-full items-center gap-1.5 rounded-full bg-warning/15 px-2.5 py-1 text-xs font-medium text-foreground"
        >
          <span aria-hidden className="size-2 shrink-0 rounded-full bg-warning" />
          <span className="truncate">
            {sentence(names)} também {names.length === 1 ? "está" : "estão"} aqui
          </span>
        </span>
      ) : null}
    </span>
  );
}

/** "Bia", "Bia e Caio", "Bia, Caio e mais 2": só o primeiro nome, que é como a equipe se chama. */
function sentence(names: string[]): string {
  const shown = names
    .slice(0, MAX_NAMES)
    .map((name) => (name === "Alguém da equipe" ? name : name.split(" ")[0]!));
  const rest = names.length - shown.length;
  return new Intl.ListFormat("pt-BR").format(rest > 0 ? [...shown, `mais ${rest}`] : shown);
}
