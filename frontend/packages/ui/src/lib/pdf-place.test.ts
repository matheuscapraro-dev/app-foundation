import { beforeEach, describe, expect, it } from "vitest";
import { pdfPlaceKey, recallPdfPlace, rememberPdfPlace } from "@foundation/ui/lib/pdf-place";

describe("onde a pessoa parou no PDF", () => {
  beforeEach(() => localStorage.clear());

  it("identifica o documento pelo caminho, sem a assinatura do endereço", () => {
    expect(pdfPlaceKey("/api/files/1/open?sig=abc")).toBe("/api/files/1/open");
    expect(pdfPlaceKey("https://cdn.example/a/b.pdf?X-Amz-Signature=1#page=2")).toBe("/a/b.pdf");
  });

  it("lembra a página e o giro, e reabre no mesmo lugar com outra assinatura", () => {
    rememberPdfPlace("/files/1?sig=a", { page: 7, rotation: 90 });
    expect(recallPdfPlace("/files/1?sig=b")).toEqual({ page: 7, rotation: 90 });
    expect(recallPdfPlace("/files/2")).toBeNull();
  });

  it("esquece quando a pessoa volta ao começo", () => {
    rememberPdfPlace("/files/1", { page: 3, rotation: 0 });
    rememberPdfPlace("/files/1", { page: 1, rotation: 0 });
    expect(recallPdfPlace("/files/1")).toBeNull();
  });

  it("guarda só os documentos mais recentes", () => {
    for (let index = 0; index < 45; index += 1) {
      rememberPdfPlace(`/files/${index}`, { page: 2, rotation: 0 }, index);
    }
    expect(recallPdfPlace("/files/0")).toBeNull();
    expect(recallPdfPlace("/files/44")).toEqual({ page: 2, rotation: 0 });
  });

  it("ignora o que não for um lugar válido", () => {
    localStorage.setItem(
      "foundation:pdf-places",
      JSON.stringify({ "/files/1": { page: "x", rotation: 45 } }),
    );
    expect(recallPdfPlace("/files/1")).toBeNull();
    localStorage.setItem("foundation:pdf-places", "não é json");
    expect(recallPdfPlace("/files/1")).toBeNull();
  });
});
