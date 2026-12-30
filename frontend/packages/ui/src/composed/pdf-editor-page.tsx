import type { PDFDocumentProxy } from "pdfjs-dist";
import { useEffect, useRef, useState } from "react";
import { Spinner } from "@foundation/ui/components/spinner";
import { marksOf, type MeasureText, type PdfEdit } from "@foundation/ui/lib/pdf-edit";
import { PDF_EDIT_FONT } from "@foundation/ui/lib/pdf-edit-page";
import { cn } from "@foundation/ui/lib/utils";

/** O desenho nítido até aqui; mais perto que isso, a imagem só cresce (o canvas tem limite de memória). */
const MAX_CANVAS_PIXELS = 16_000_000;

/** A página desenhada pelo PDF.js no tamanho da tela. */
export function PageCanvas({ pdf, page, zoom }: { pdf: PDFDocumentProxy; page: number; zoom: number }) {
  const canvas = useRef<HTMLCanvasElement | null>(null);
  const [drawn, setDrawn] = useState<number | null>(null);

  useEffect(() => {
    let task: { cancel: () => void } | null = null;
    let cancelled = false;
    // Espera o zoom parar: redesenhar a folha a cada passo trava a tela.
    const timer = setTimeout(() => {
      void (async () => {
        const source = await pdf.getPage(page);
        const target = canvas.current;
        if (cancelled || !target) return;
        const base = source.getViewport({ scale: 1 });
        const wanted = zoom * (window.devicePixelRatio || 1);
        const scale = Math.min(wanted, Math.sqrt(MAX_CANVAS_PIXELS / (base.width * base.height)));
        const viewport = source.getViewport({ scale });
        // Desenha fora da tela e só troca pronto, para a página não piscar em branco.
        const buffer = document.createElement("canvas");
        buffer.width = Math.round(viewport.width);
        buffer.height = Math.round(viewport.height);
        const render = source.render({ canvas: buffer, viewport });
        task = render;
        await render.promise;
        if (cancelled) return;
        target.width = buffer.width;
        target.height = buffer.height;
        target.getContext("2d")?.drawImage(buffer, 0, 0);
        setDrawn(page);
      })().catch(() => undefined);
    }, 60);
    return () => {
      cancelled = true;
      clearTimeout(timer);
      task?.cancel();
    };
  }, [pdf, page, zoom]);

  return (
    <>
      <canvas ref={canvas} aria-hidden className={cn("size-full", drawn !== page && "invisible")} />
      {drawn !== page ? (
        <Spinner className="absolute top-1/2 left-1/2 size-6 -translate-1/2" aria-label="Abrindo a página" />
      ) : null}
    </>
  );
}

/** A edição desenhada como vai sair no arquivo. */
export function EditMarks({ edit, measure }: { edit: PdfEdit; measure: MeasureText }) {
  return marksOf(edit, measure).map((mark, index) =>
    mark.type === "text" ? (
      <text
        key={index}
        transform={`translate(${mark.x} ${mark.y}) rotate(${mark.angle})`}
        fontFamily={`"${PDF_EDIT_FONT}", Arial, sans-serif`}
        fontSize={mark.size}
        fill={mark.color}
        xmlSpace="preserve"
      >
        {mark.text}
      </text>
    ) : (
      <path
        key={index}
        d={mark.d}
        fill={mark.fill ?? "none"}
        stroke={mark.stroke ?? "none"}
        strokeWidth={mark.stroke ? (mark.width ?? 1) : 0}
      />
    ),
  );
}
