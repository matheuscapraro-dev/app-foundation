// Regras puras dos arquivos: tamanho legível, conferir um arquivo antes de enviar e o ícone de cada
// tipo. Sem React nem rede.
import type { FilePolicy } from "@foundation/app-shell/files/types";

const sizeFormatter = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 1 });

/** "820 bytes", "12,4 KB", "3,2 MB". */
export function formatFileSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} ${bytes === 1 ? "byte" : "bytes"}`;
  const units = ["KB", "MB", "GB"];
  let value = bytes / 1024;
  let unit = 0;
  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024;
    unit++;
  }
  return `${sizeFormatter.format(value)} ${units[unit]}`;
}

/** A extensão em minúsculas, com o ponto (".pdf"), ou vazio. */
export function extensionOf(fileName: string): string {
  const dot = fileName.lastIndexOf(".");
  return dot > 0 ? fileName.slice(dot).toLowerCase() : "";
}

/**
 * Por que o arquivo não pode ser enviado, ou nulo se pode. É só um adianto para a pessoa não
 * esperar o envio: quem decide é a API, que confere o conteúdo.
 */
export function rejectReason(file: File, policy: FilePolicy): string | null {
  if (file.size === 0) return "O arquivo está vazio.";
  if (file.size > policy.maxBytes) {
    return `Passa de ${formatFileSize(policy.maxBytes)}, o limite para este envio.`;
  }
  const accepted = policy.accept.includes(extensionOf(file.name)) || policy.accept.includes(file.type);
  return accepted ? null : `Este tipo de arquivo não é aceito. Aceitos: ${policy.acceptedLabels}.`;
}

/** O valor do atributo `accept` do seletor de arquivos. */
export function acceptAttribute(policy: FilePolicy): string {
  return policy.accept.join(",");
}

/** A família do arquivo, para o ícone: o que a pessoa reconhece de relance. */
export type FileKind =
  "pdf" | "image" | "video" | "audio" | "sheet" | "slides" | "text" | "archive" | "other";

export function fileKind(contentType: string, fileName = ""): FileKind {
  const extension = extensionOf(fileName);
  if (contentType === "application/pdf") return "pdf";
  if (contentType.startsWith("image/")) return "image";
  if (contentType.startsWith("video/")) return "video";
  if (contentType.startsWith("audio/")) return "audio";
  if (/spreadsheet|ms-excel|text\/csv/.test(contentType) || extension === ".csv") return "sheet";
  if (/presentation|powerpoint/.test(contentType)) return "slides";
  if (/wordprocessing|msword|opendocument\.text|text\/plain/.test(contentType)) return "text";
  if (/zip|compressed|x-rar|x-7z/.test(contentType)) return "archive";
  return "other";
}

export { droppedFiles, nameForPasted, pastedFiles } from "./clipboard";
