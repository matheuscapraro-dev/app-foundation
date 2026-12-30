// O que chega por Ctrl+V e por arrastar: só regras puras, leves para entrar nas telas que colam arquivos.

/**
 * Os arquivos de uma colagem (Ctrl+V), quando ela é de arquivo: um print, uma imagem copiada. Se a
 * colagem também traz texto (células de planilha, um trecho de página), vale o texto: quem copiou
 * queria o texto, e a imagem é só como o programa o desenha.
 */
export function pastedFiles(data: Pick<DataTransfer, "files" | "types"> | null): File[] {
  if (!data || data.files.length === 0 || data.types.includes("text/plain")) return [];
  return Array.from(data.files);
}

/** Os arquivos soltos numa área: pela lista de arquivos ou, quando ela vem vazia, pelos itens. */
export function droppedFiles(data: Pick<DataTransfer, "files" | "items">): File[] {
  if (data.files.length > 0) return Array.from(data.files);
  return Array.from(data.items)
    .map((item) => (item.kind === "file" ? item.getAsFile() : null))
    .filter((file): file is File => file !== null);
}

/**
 * Um print colado chega sem nome (o navegador chama de "image.png"): ganha um com a data e a hora,
 * para dar para achar depois entre os arquivos da venda.
 */
export function nameForPasted(file: File, now: Date = new Date()): File {
  if (file.name && file.name !== "image.png" && file.name !== "image.jpeg") return file;
  const pad = (value: number) => String(value).padStart(2, "0");
  const extension = file.type === "image/jpeg" ? "jpg" : (file.type.split("/")[1] ?? "png");
  const stamp = `${pad(now.getDate())}-${pad(now.getMonth() + 1)}-${now.getFullYear()} ${pad(now.getHours())}h${pad(now.getMinutes())}`;
  return new File([file], `Print ${stamp}.${extension}`, { type: file.type, lastModified: now.getTime() });
}
