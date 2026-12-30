import { Trash2Icon } from "lucide-react";
import { useEffect, useId, useRef } from "react";
import { Button } from "@foundation/ui/components/button";
import { Checkbox } from "@foundation/ui/components/checkbox";
import { Input } from "@foundation/ui/components/input";
import { Label } from "@foundation/ui/components/label";
import { Textarea } from "@foundation/ui/components/textarea";
import { SegmentedControl } from "@foundation/ui/composed/segmented-control";
import {
  labelOf,
  PDF_EDIT_COLORS,
  type PdfAngle,
  type PdfEdit,
  type PdfRoughnessProcess,
} from "@foundation/ui/lib/pdf-edit";
import { cn } from "@foundation/ui/lib/utils";

const SYMBOLS = ["Ø", "±", "°", "R", "×", "≤", "≥", "H7"] as const;

const ANGLES: { value: `${PdfAngle}`; label: string }[] = [
  { value: "0", label: "0°" },
  { value: "270", label: "90°" },
  { value: "90", label: "−90°" },
];

const PROCESSES: { value: PdfRoughnessProcess; label: string }[] = [
  { value: "any", label: "Livre" },
  { value: "machined", label: "Usinada" },
  { value: "unmachined", label: "Sem usinar" },
];

const TEXT_LABEL: Partial<Record<PdfEdit["kind"], string>> = {
  replace: "Texto novo",
  roughness: "Valor",
  critical: "Aviso",
};

type PdfEditorFieldsProps = {
  edit: PdfEdit;
  disabled: boolean;
  /** Acabou de ser criada: o cursor entra no texto, todo selecionado, para digitar por cima. */
  fresh: boolean;
  onChange: (edit: PdfEdit, tag: string) => void;
  onRemove: () => void;
};

/** O que se ajusta na edição escolhida: o texto, a tolerância, o tamanho, a cor. */
export function PdfEditorFields({ edit, disabled, fresh, onChange, onRemove }: PdfEditorFieldsProps) {
  const id = useId();
  const field = useRef<HTMLTextAreaElement | null>(null);
  useEffect(() => {
    if (fresh) field.current?.select();
  }, [fresh, edit.id]);

  const set = (patch: Partial<Record<string, unknown>>) =>
    onChange({ ...edit, ...patch } as PdfEdit, `fields:${edit.id}:${Object.keys(patch).join()}`);

  const insert = (symbol: string) => {
    if (!("text" in edit)) return;
    const input = field.current;
    const [start, end] = [input?.selectionStart ?? edit.text.length, input?.selectionEnd ?? edit.text.length];
    set({ text: edit.text.slice(0, start) + symbol + edit.text.slice(end) });
    requestAnimationFrame(() => {
      input?.focus();
      input?.setSelectionRange(start + symbol.length, start + symbol.length);
    });
  };

  return (
    <fieldset disabled={disabled} className="grid gap-3">
      <legend className="sr-only">{labelOf(edit)}</legend>
      {"text" in edit ? (
        <div className="grid gap-1.5">
          <Label htmlFor={`${id}-text`}>{TEXT_LABEL[edit.kind] ?? "Texto"}</Label>
          <Textarea
            // Outra edição, outro campo: o cursor já entra no texto dela.
            key={edit.id}
            ref={field}
            id={`${id}-text`}
            value={edit.text}
            rows={edit.kind === "note" ? 3 : 2}
            maxLength={1000}
            onChange={(event) => set({ text: event.target.value })}
          />
          {edit.kind === "replace" && edit.original ? (
            <p className="text-xs text-muted-foreground">No desenho estava: {edit.original}</p>
          ) : null}
          <div role="group" aria-label="Símbolos" className="flex flex-wrap gap-1">
            {SYMBOLS.map((symbol) => (
              <Button
                key={symbol}
                type="button"
                variant="outline"
                size="xs"
                aria-label={`Inserir ${symbol}`}
                onClick={() => insert(symbol)}
              >
                {symbol}
              </Button>
            ))}
          </div>
        </div>
      ) : null}

      {edit.kind === "note" || edit.kind === "replace" ? (
        <div className="grid grid-cols-2 gap-2">
          <div className="grid gap-1.5">
            <Label htmlFor={`${id}-upper`}>Tolerância superior</Label>
            <Input
              id={`${id}-upper`}
              value={edit.upper ?? ""}
              placeholder="+0,02"
              maxLength={20}
              onChange={(event) => set({ upper: event.target.value })}
            />
          </div>
          <div className="grid gap-1.5">
            <Label htmlFor={`${id}-lower`}>Tolerância inferior</Label>
            <Input
              id={`${id}-lower`}
              value={edit.lower ?? ""}
              placeholder="0"
              maxLength={20}
              onChange={(event) => set({ lower: event.target.value })}
            />
          </div>
        </div>
      ) : null}

      {edit.kind === "roughness" ? (
        <SegmentedControl
          label="Tipo de superfície"
          value={edit.process}
          onValueChange={(process) => set({ process })}
          options={PROCESSES}
          stretch
        />
      ) : null}

      {"size" in edit ? (
        <div className="grid gap-1.5">
          <Label htmlFor={`${id}-size`}>Tamanho da letra</Label>
          <input
            id={`${id}-size`}
            type="range"
            min={4}
            max={48}
            step={0.5}
            value={edit.size}
            aria-valuetext={`${edit.size.toLocaleString("pt-BR")} pontos`}
            onChange={(event) => set({ size: Number(event.target.value) })}
            className="w-full accent-primary"
          />
        </div>
      ) : null}

      {"angle" in edit ? (
        <SegmentedControl
          label="Direção do texto"
          value={`${edit.angle === 180 ? 0 : edit.angle}`}
          onValueChange={(angle) => set({ angle: Number(angle) as PdfAngle })}
          options={ANGLES}
          stretch
        />
      ) : null}

      {"color" in edit ? (
        <div role="group" aria-label="Cor" className="flex gap-2">
          {PDF_EDIT_COLORS.map(({ value, label }) => (
            <button
              key={value}
              type="button"
              aria-label={label}
              aria-pressed={edit.color === value}
              onClick={() => set({ color: value })}
              style={{ backgroundColor: value }}
              className={cn(
                "size-7 rounded-full ring-offset-2 ring-offset-background outline-none focus-visible:ring-3 focus-visible:ring-ring/50 pointer-coarse:size-9",
                edit.color === value && "ring-2 ring-foreground",
              )}
            />
          ))}
        </div>
      ) : null}

      {edit.kind === "note" ? (
        <div className="flex items-center gap-2">
          <Checkbox
            id={`${id}-boxed`}
            checked={edit.boxed}
            onCheckedChange={(boxed) => set({ boxed: boxed === true })}
          />
          <Label htmlFor={`${id}-boxed`}>Fundo branco com borda</Label>
        </div>
      ) : null}

      <Button type="button" variant="outline" size="sm" onClick={onRemove}>
        <Trash2Icon />
        Tirar esta edição
      </Button>
    </fieldset>
  );
}
