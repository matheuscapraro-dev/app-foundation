// Os nomes que a pessoa lê na auditoria. A trilha guarda o nome técnico do registro e do campo (o da
// API); aqui eles viram português, com as mesmas palavras das telas. O que faltar aparece com o nome
// técnico: nada some da auditoria. O registro novo do app entra em `entities`, `fields` e `words`.
import type { AuditDictionary } from "@foundation/app-shell/audit/types";

const entities: Record<string, string> = {
  // O que todo app tem.
  note: "Nota",
  "note-attachment": "Arquivo da nota",
  "stored-file": "Arquivo",
  "saved-view": "Visão salva",
  "label-group": "Grupo de etiquetas",
  label: "Etiqueta",
  "label-assignment": "Etiqueta aplicada",
  tenant: "Empresa",
  user: "Pessoa",
  membership: "Pessoa na equipe",
  invitation: "Convite",
};

/** Por campo, ou por `tipo.campo` quando o mesmo campo muda de nome conforme o registro. */
const fields: Record<string, string> = {
  Name: "Nome",
  Title: "Título",
  Description: "Descrição",
  Email: "E-mail",
  Role: "Papel",
  Color: "Cor",
  Body: "Texto",
  FileName: "Nome do arquivo",
  FileId: "Arquivo",
  ContentType: "Formato",
  Purpose: "Uso",
  Size: "Tamanho",
  UploadedBy: "Enviado por",
};

/** As palavras de um campo de lista fechada, por `tipo.campo` ou só pelo campo. */
const words: Record<string, Record<string, string>> = {
  Role: { Owner: "Dono", Admin: "Administrador", Manager: "Gestor", Agent: "Operador" },
};

export function auditDictionary(): AuditDictionary {
  return {
    entities,
    fields,
    value: (field, value, entry) =>
      typeof value === "string"
        ? (words[`${entry.entityType}.${field}`] ?? words[field])?.[value]
        : undefined,
  };
}
