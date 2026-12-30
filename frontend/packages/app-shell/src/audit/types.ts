// O que a rota `GET /api/v1/audit` da plataforma devolve: a trilha de auditoria de um registro.

/** `Restored`: voltou de uma exclusão (o app guarda o registro excluído e deixa restaurar). */
export type AuditOperation = "Created" | "Updated" | "Deleted" | "Action" | "Restored";

/** Quem fez: pessoa, agente, automação, integração, sistema ou carga. */
export type AuditActorKind = "person" | "agent" | "automation" | "integration" | "system" | "import";

export type AuditActor = {
  kind: AuditActorKind | (string & {});
  id: string | null;
  /** O nome como estava na hora; some se a pessoa for removida depois. */
  name: string | null;
  /** Por onde veio (a tela, o Assistente, uma rotina, outro app). */
  origin: string | null;
};

export type AuditChange = {
  field: string;
  before: unknown;
  after: unknown;
  /** Quando o valor é o id de outro registro ou de uma pessoa: o nome que a pessoa reconhece. */
  beforeLabel?: string | null;
  afterLabel?: string | null;
  /** Campo sensível: mudou, e o valor não é guardado. */
  masked: boolean;
  /** O texto passou do limite e foi cortado. */
  truncated: boolean;
};

/** Um dado de outro registro: o tipo dele, o campo e o valor. */
export type AuditFact = { entityType: string; field: string; value: unknown };

export type AuditEntry = {
  id: string;
  occurredAt: string;
  /** As linhas da mesma gravação têm o mesmo lote. */
  batchId: string;
  operation: AuditOperation;
  action: string | null;
  entityType: string;
  entityId: string;
  rootType: string;
  rootId: string;
  /** O nome que o registro tinha na hora (o título, o nome do arquivo); as linhas antigas não têm. */
  entityLabel?: string | null;
  /** O que se sabe de quem dá nome ao registro: do arquivo de um anexo, o tamanho e a assinatura. */
  entityFacts?: AuditFact[] | null;
  /** A exclusão de um registro que quem lê ainda pode trazer de volta: a linha ganha o botão "Restaurar". */
  restorable?: boolean;
  changes: AuditChange[];
  details: unknown;
  reason: string | null;
  actor: AuditActor;
};

export type AuditPage = {
  items: AuditEntry[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};

/** Uma fatia da trilha (`GET /api/v1/audit/trail`) e de onde continuar; `next` nulo: acabou. */
export type AuditSlice = { items: AuditEntry[]; next: string | null };

/** O resumo de uma trilha (`GET /api/v1/audit/summary`): o que monta as abas e o filtro por pessoa. */
export type AuditSummary = {
  total: number;
  types: { entityType: string; count: number }[];
  actors: { actor: AuditActor; count: number }[];
  first: string | null;
  last: string | null;
};

/** O registro cuja trilha se quer ver, pelo nome estável que o app deu no backend (ex.: `deal`). */
export type AuditTarget = { entityType: string; entityId: string };

/**
 * Os nomes que a pessoa lê. A trilha guarda nomes técnicos (`deal`, `ownerId`); o app traduz.
 * O que não estiver aqui aparece com o nome técnico, para nada sumir da auditoria.
 */
export type AuditDictionary = {
  /** Tipo de registro → nome (ex.: `deal: "Oportunidade"`). */
  entities?: Record<string, string>;
  /** Campo → nome, por `tipo.campo` ou só `campo` (ex.: `"deal.value": "Valor"`, `title: "Título"`). */
  fields?: Record<string, string>;
  /** Ação registrada à mão → frase (ex.: `"deal.exported": "exportou"`). */
  actions?: Record<string, string>;
  /** Por onde veio → nome, para o que não é app do ecossistema ou tem outro nome aqui (ex.: `portal: "Portal do fornecedor"`). */
  origins?: Record<string, string>;
  /**
   * O nome do registro de uma linha, para a tela geral dizer qual foi ("excluiu Oportunidade ·
   * Flanges"). Em geral sai do retrato (`changes`). Sem isto, a linha diz só o tipo.
   */
  recordName?: (entry: AuditEntry) => string | undefined;
  /**
   * As abas da gaveta de um registro, quando o app quer juntar tipos numa só ("Arquivos": anexos e
   * documentos). Sem isto, cada tipo que pertence ao registro vira uma aba com o nome dele.
   */
  parts?: readonly { label: string; types: readonly string[] }[];
  /**
   * O valor de um campo como a pessoa lê (um id vira o nome, um número vira dinheiro). Devolva
   * `undefined` para o formato padrão.
   */
  value?: (field: string, value: unknown, entry: AuditEntry) => string | undefined;
  /**
   * O campo mudou porque outro mudou (a data que andou, o total refeito), e não por decisão de alguém. A
   * tela mostra primeiro o que a pessoa decidiu e deixa isto recolhido, a um clique. Sem isto, tudo é decisão.
   */
  isConsequence?: (field: string, entry: AuditEntry) => boolean;
};

/** Os filtros da tela geral de auditoria. Vazio: tudo o que aconteceu na empresa. */
export type AuditLogFilters = {
  operation?: AuditOperation;
  entityType?: string;
  /** Só estes tipos (uma aba da gaveta). */
  parts?: readonly string[];
  /** Só o que esta pessoa fez. */
  actorId?: string;
  /** O período, em dias (`AAAA-MM-DD`), as duas pontas incluídas. */
  from?: string;
  to?: string;
  /** Um trecho do nome do registro ou de quem fez. */
  search?: string;
};
