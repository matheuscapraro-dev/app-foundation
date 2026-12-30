// Onde a pessoa parou em cada PDF (a página e o giro), para reabrir no mesmo lugar. Fica no navegador dela: é uma
// conveniência, e o leitor funciona igual sem isso (janela anônima, armazenamento bloqueado).

export type PdfPlace = { page: number; rotation: number };

type Stored = PdfPlace & { at: number };

const KEY = "foundation:pdf-places";

/** Só os últimos documentos lidos: a lista não cresce para sempre. */
const LIMIT = 40;

/** O documento, pelo caminho do endereço: a assinatura e os parâmetros mudam a cada abertura, o caminho não. */
export function pdfPlaceKey(src: string): string {
  try {
    return new URL(src, "http://local").pathname;
  } catch {
    return src;
  }
}

function read(): Record<string, Stored> {
  try {
    const parsed: unknown = JSON.parse(localStorage.getItem(KEY) ?? "{}");
    return parsed !== null && typeof parsed === "object" ? (parsed as Record<string, Stored>) : {};
  } catch {
    return {};
  }
}

function write(places: Record<string, Stored>): void {
  try {
    localStorage.setItem(KEY, JSON.stringify(places));
  } catch {
    // Sem armazenamento, o documento só abre do começo.
  }
}

const valid = (place: Partial<Stored> | undefined): place is Stored =>
  place !== undefined &&
  Number.isInteger(place.page) &&
  (place.page ?? 0) >= 1 &&
  [0, 90, 180, 270].includes(place.rotation ?? -1);

/** Onde a pessoa parou neste PDF, ou `null` quando ela não passou do começo. */
export function recallPdfPlace(src: string): PdfPlace | null {
  const place = read()[pdfPlaceKey(src)];
  return valid(place) ? { page: place.page, rotation: place.rotation } : null;
}

/** Guarda o lugar. No começo e sem giro não há o que lembrar: a anotação sai. */
export function rememberPdfPlace(src: string, place: PdfPlace, now: number = Date.now()): void {
  const places = read();
  const key = pdfPlaceKey(src);
  if (place.page <= 1 && place.rotation === 0) {
    if (!(key in places)) return;
    delete places[key];
  } else {
    places[key] = { page: place.page, rotation: place.rotation, at: now };
  }
  const kept = Object.entries(places)
    .sort(([, a], [, b]) => (b.at ?? 0) - (a.at ?? 0))
    .slice(0, LIMIT);
  write(Object.fromEntries(kept));
}
