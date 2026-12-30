// Os contratos dos arquivos da plataforma (Foundation.Files): o envio direto ao storage e as
// regras de um uso. Cada módulo que aceita arquivos expõe as rotas dele com estes formatos.

/** O pedido que o navegador faz para mandar os bytes direto ao storage. */
export type UploadTarget = {
  /** Absoluto (storage de nuvem) ou relativo à API (disco local, no desenvolvimento). */
  url: string;
  method: string;
  /** Os cabeçalhos que precisam ir exatamente assim (o `Content-Type` é assinado). */
  headers: Record<string, string>;
  expiresAt: string;
};

/** Um envio reservado: o id do arquivo (que vai junto ao salvar) e para onde mandar os bytes. */
export type FileUpload = { fileId: string; upload: UploadTarget };

/** As regras de um uso, para a tela recusar antes de enviar. */
export type FilePolicy = {
  purpose: string;
  maxBytes: number;
  /** Extensões e tipos aceitos, no formato do atributo `accept`. */
  accept: string[];
  /** "PDF, DOCX, PNG...". */
  acceptedLabels: string;
};
