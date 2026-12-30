// O texto que o PDF já tem, com o lugar de cada pedaço na página como ela aparece: é o que deixa trocar uma medida
// clicando nela. Desenho escaneado não tem texto, e aí a pessoa marca a área com o mouse.
import type { PdfAngle, PdfPoint, PdfRect } from "@foundation/ui/lib/pdf-edit";

/** Um pedaço de texto como o PDF.js entrega (`getTextContent`). */
export type RawPdfText = { str: string; transform: number[]; width: number; height: number };

export type PdfTextRun = { text: string; area: PdfRect; size: number; angle: PdfAngle };

// eslint-disable-next-line no-control-regex -- são justamente os caracteres de controle que se procura
const UNREADABLE = /[\u0000-\u0008\u000b-\u001f\ufffd\ue000-\uf8ff]/;

type Line = { text: string; along: number; end: number; across: number; size: number; angle: PdfAngle };

const ASCENT = 0.92;
const DESCENT = 0.26;
/** Letra estreita chega a 2 vezes; acima disto a altura informada não é a da letra. */
const DISTORTED = 3;
/** Até 5° ainda é texto reto (página escaneada torta), em quartos de volta. */
const SLANT = 5 / 90;

function lineOf(item: RawPdfText, view: number[]): Line | null {
  if (item.str.trim() === "") return null;
  const [va, vb, vc, vd, ve, vf] = view as [number, number, number, number, number, number];
  const [a, b, c, d, e, f] = item.transform as [number, number, number, number, number, number];
  const direction = { x: va * a + vc * b, y: vb * a + vd * b };
  const up = { x: va * c + vc * d, y: vb * c + vd * d };
  const origin = { x: va * e + vc * f + ve, y: vb * e + vd * f + vf };
  const quarter = (Math.atan2(direction.y, direction.x) * 2) / Math.PI;
  const turns = Math.round(quarter);
  // Cota inclinada fica de fora: a caixa reta em volta dela pegaria o desenho. A pessoa marca a área à mão.
  if (Math.abs(quarter - turns) > SLANT) return null;
  const angle = ((((turns % 4) + 4) % 4) * 90) as PdfAngle;
  const wide = Math.hypot(direction.x, direction.y);
  const tall = Math.hypot(up.x, up.y) || item.height;
  // Fonte desenhada pelo CAD (Type 3) pode vir com a altura noutra escala (20 vezes a largura): vale a da escrita.
  const size = tall > wide * DISTORTED ? wide * 1.2 : tall;
  // `along` anda no sentido da escrita e `across` desce de linha em linha, qualquer que seja o giro.
  const [along, across] =
    angle === 0
      ? [origin.x, origin.y]
      : angle === 90
        ? [origin.y, -origin.x]
        : angle === 180
          ? [-origin.x, -origin.y]
          : [-origin.y, origin.x];
  return { text: item.str, along, end: along + item.width * Math.hypot(va, vb), across, size, angle };
}

function runOf({ text, along, end, across, size, angle }: Line): PdfTextRun {
  const [top, height, width] = [across - size * ASCENT, size * (ASCENT + DESCENT), end - along];
  const area =
    angle === 0
      ? { x: along, y: top, width, height }
      : angle === 90
        ? { x: -(top + height), y: along, width: height, height: width }
        : angle === 180
          ? { x: -end, y: -(top + height), width, height }
          : { x: top, y: -end, width: height, height: width };
  // Fonte sem tabela de letras devolve códigos no lugar do texto: a área serve, o texto não.
  return { text: UNREADABLE.test(text) ? "" : text.trim(), area, size, angle };
}

/**
 * Os textos da página. O CAD quebra uma cota em pedaços ("Ø", "20", "H7"): os vizinhos na mesma linha viram um só,
 * senão clicar na medida pegaria meia medida.
 * @param view a matriz do `viewport` do PDF.js em escala 1 (do PDF para a página como aparece).
 */
export function textRuns(items: readonly RawPdfText[], view: number[]): PdfTextRun[] {
  const lines = items
    .map((item) => lineOf(item, view))
    .filter((line): line is Line => line !== null)
    .sort((a, b) => a.angle - b.angle || a.across - b.across || a.along - b.along);
  const joined: Line[] = [];
  for (const line of lines) {
    const before = joined.findLast(
      (other) =>
        other.angle === line.angle &&
        Math.abs(other.across - line.across) < Math.min(other.size, line.size) * 0.25 &&
        Math.abs(other.size - line.size) < Math.max(other.size, line.size) * 0.35 &&
        line.along - other.end < Math.min(other.size, line.size) * 0.5 &&
        // Há CAD que informa toda letra mais larga do que é: a seguinte começa antes de a anterior "acabar".
        line.along - other.end > -other.size,
    );
    if (!before) {
      joined.push({ ...line });
      continue;
    }
    const gap = line.along - before.end > before.size * 0.15 && !/\s$/.test(before.text);
    before.text += (gap ? " " : "") + line.text;
    before.end = Math.max(before.end, line.end);
    before.size = Math.max(before.size, line.size);
  }
  return joined.map(runOf);
}

/** O texto debaixo do ponto (o menor, quando há mais de um), com uma folga para o dedo. */
export function textAt(runs: readonly PdfTextRun[], point: PdfPoint, slack = 2): PdfTextRun | null {
  const hits = runs.filter(
    ({ area }) =>
      point.x >= area.x - slack &&
      point.x <= area.x + area.width + slack &&
      point.y >= area.y - slack &&
      point.y <= area.y + area.height + slack,
  );
  return hits.sort((a, b) => a.area.width * a.area.height - b.area.width * b.area.height)[0] ?? null;
}
