/** Espelha `AuditNames` da API: os registros que têm botão de auditoria na tela. */
export const AuditRecord = {
  Note: "note",
} as const;

export type AuditRecordType = (typeof AuditRecord)[keyof typeof AuditRecord];
