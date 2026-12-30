// Grava as edições num PDF novo, no navegador. Duas regras:
//
// 1. Página em que algo foi apagado ou trocado é refeita como imagem: cobrir de branco deixaria a medida antiga (ou o
//    nome do cliente) dentro do arquivo, ao alcance de quem copia o texto. Página que só ganhou notas segue em vetor.
// 2. O arquivo é montado do zero, só com as páginas: nada do original que não esteja nelas (metadados, anexos,
//    páginas trocadas) vai junto.
//
// Pesado: carregue sob demanda (`import()`), como o editor faz.
import fontkit from "@cantoo/fontkit";
import {
  concatTransformationMatrix,
  degrees,
  PDFArray,
  PDFDict,
  PDFDocument,
  PDFName,
  popGraphicsState,
  pushGraphicsState,
  rgb,
  type PDFPage,
} from "@cantoo/pdf-lib";
import {
  marksOf,
  removesContent,
  type MeasureText,
  type PdfEdit,
  type PdfPageSize,
} from "@foundation/ui/lib/pdf-edit";

export type PageImage = { bytes: Uint8Array; type: "image/jpeg" | "image/png" };

export type WritePdfOptions = {
  /** O PDF original. */
  source: Uint8Array;
  edits: readonly PdfEdit[];
  /** O tamanho de cada página como ela aparece, e a matriz do `viewport` em escala 1. */
  pages: readonly (PdfPageSize & { transform: number[] })[];
  /** A fonte das notas (TrueType), a mesma que a tela usa para medir. */
  font: Uint8Array;
  /** A página como imagem, já com as áreas de `edits` em branco. */
  rasterize: (page: number, edits: readonly PdfEdit[]) => Promise<PageImage>;
  title: string;
  /** O que vai miúdo na margem de baixo de cada página: a revisão e a data, para não confundir cópias. */
  stamp?: string;
};

const PAGE_LINKS = ["AA", "B", "StructParents", "Metadata", "PieceInfo"];
const ANNOTATION_LINKS = ["A", "AA", "Dest", "IRT", "P", "PA", "Popup", "StructParent"];

/** Tira da página o que aponta para outras: copiar uma traria junto o conteúdo da que foi refeita. */
function detach(page: PDFPage): void {
  for (const key of PAGE_LINKS) page.node.delete(PDFName.of(key));
  const annotations = page.node.lookupMaybe(PDFName.of("Annots"), PDFArray);
  for (let index = 0; index < (annotations?.size() ?? 0); index += 1) {
    const annotation = annotations?.lookup(index);
    if (!(annotation instanceof PDFDict)) continue;
    for (const key of ANNOTATION_LINKS) annotation.delete(PDFName.of(key));
    // Campo de formulário guarda os irmãos (de outras páginas) no pai.
    annotation.delete(PDFName.of("Parent"));
  }
}

const color = (hex: string) => {
  const value = Number.parseInt(hex.slice(1), 16);
  return rgb(((value >> 16) & 255) / 255, ((value >> 8) & 255) / 255, (value & 255) / 255);
};

/** Da página como aparece (y para cima, a partir de baixo) para as coordenadas do PDF: desfaz giro e recorte. */
function toPdf(transform: number[], height: number): [number, number, number, number, number, number] {
  const [a, b, c, d, e, f] = transform as [number, number, number, number, number, number];
  const det = a * d - b * c;
  const [ia, ib, ic, id] = [d / det, -b / det, -c / det, a / det];
  const [ie, jf] = [(c * f - d * e) / det, (b * e - a * f) / det];
  return [ia, ib, -ic, -id, ic * height + ie, id * height + jf];
}

/** Abre para copiar as páginas; `null` quando a biblioteca não consegue (senha, arquivo torto). */
async function openSource(source: Uint8Array, count: number): Promise<PDFDocument | null> {
  try {
    const document = await PDFDocument.load(source, { updateMetadata: false });
    if (document.getPageCount() !== count) return null;
    document.getPages().forEach(detach);
    return document;
  } catch {
    return null;
  }
}

export async function writePdf(options: WritePdfOptions): Promise<Uint8Array> {
  const { source, edits, pages, font: fontBytes, rasterize, title, stamp } = options;
  const original = await openSource(source, pages.length);
  const output = await PDFDocument.create();
  output.registerFontkit(fontkit);
  const font = await output.embedFont(fontBytes, { subset: true });
  const measure: MeasureText = (text, size) => font.widthOfTextAtSize(text, size);

  for (const [index, size] of pages.entries()) {
    const here = edits.filter((edit) => edit.page === index + 1);
    // Arquivo que a biblioteca não abre (protegido, por exemplo) ainda se mostra: sai inteiro como imagem.
    const asImage = original === null || here.some(removesContent);
    let page: PDFPage;
    if (asImage) {
      const image = await rasterize(index + 1, here.filter(removesContent));
      const embedded =
        image.type === "image/png" ? await output.embedPng(image.bytes) : await output.embedJpg(image.bytes);
      page = output.addPage([size.width, size.height]);
      page.drawImage(embedded, { x: 0, y: 0, width: size.width, height: size.height });
    } else {
      const [copied] = await output.copyPages(original, [index]);
      page = output.addPage(copied);
    }
    if (here.length === 0 && !stamp) continue;

    page.pushOperators(pushGraphicsState());
    if (!asImage) page.pushOperators(concatTransformationMatrix(...toPdf(size.transform, size.height)));
    for (const mark of here.flatMap((edit) => marksOf(edit, measure))) {
      if (mark.type === "text") {
        page.drawText(mark.text, {
          x: mark.x,
          y: size.height - mark.y,
          size: mark.size,
          font,
          color: color(mark.color),
          rotate: degrees(-mark.angle),
        });
      } else {
        page.drawSvgPath(mark.d, {
          x: 0,
          y: size.height,
          color: mark.fill ? color(mark.fill) : undefined,
          borderColor: mark.stroke ? color(mark.stroke) : undefined,
          borderWidth: mark.stroke ? (mark.width ?? 1) : 0,
        });
      }
    }
    if (stamp) page.drawText(stamp, { x: 34, y: 11, size: 6, font, color: color("#374151") });
    page.pushOperators(popGraphicsState());
  }

  output.setTitle(title);
  output.setProducer("Foundation");
  output.setCreator("Foundation");
  return output.save();
}
