// Os nomes que a auditoria já sabe em todos os apps; o que é de um app só vem no dicionário dele.

export const actorKinds: Record<string, string> = {
  agent: "Agente",
  automation: "Automação",
  integration: "Integração",
  system: "Sistema",
  import: "Carga de dados",
};

/**
 * Os apps do ecossistema pelo código com que assinam o que mudam em outro app. O app só diz em
 * `origins` o que chama de outro jeito.
 */
export const ecosystem: Record<string, string> = {
  sample: "Exemplo",
  worker: "Worker",
};

/**
 * Os registros e os campos que vêm dos pacotes (pessoas, convites, notas, arquivos) e
 * por isso têm o mesmo nome em todos os apps. O app só diz em `entities` e `fields` o que chama de outro jeito.
 */
export const sharedEntities: Record<string, string> = {
  tenant: "Empresa",
  user: "Pessoa",
  membership: "Pessoa na equipe",
  invitation: "Convite",
  note: "Nota",
  "note-attachment": "Arquivo da nota",
  "stored-file": "Arquivo",
  label: "Etiqueta",
  "label-assignment": "Etiqueta aplicada",
  "saved-view": "Visão salva",
};

export const sharedFields: Record<string, string> = {
  CreatedAt: "Criado em",
  "note.Body": "Texto",
  "note.Pinned": "Fixada",
  "note.AuthorId": "Autor",
  "note.MentionedUserIds": "Pessoas marcadas",
};

export const sharedValues: Record<string, Record<string, string>> = {};
