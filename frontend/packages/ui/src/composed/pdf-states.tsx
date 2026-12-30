import { DownloadIcon, ExternalLinkIcon, FileWarningIcon, LockIcon, XIcon } from "lucide-react";
import { useState, type FormEvent, type ReactNode } from "react";
import { Button, buttonVariants } from "@foundation/ui/components/button";
import { Input } from "@foundation/ui/components/input";
import { Skeleton } from "@foundation/ui/components/skeleton";
import { Spinner } from "@foundation/ui/components/spinner";
import { ErrorState } from "@foundation/ui/composed/error-state";
import type { PdfFailure } from "@foundation/ui/hooks/use-pdf-document";
import { cn } from "@foundation/ui/lib/utils";

// Os estados do leitor de PDF em volta do documento: abrindo, pedindo a senha, sem abrir, e os avisos.

/** Enquanto baixa: a página em esboço e, quando o servidor diz o tamanho, quanto já chegou. */
export function PdfLoading({ progress }: { progress: number | null }) {
  return (
    <div role="status" className="absolute inset-0 flex flex-col items-center overflow-hidden p-4 pt-8">
      <div className="absolute inset-x-0 top-0 h-0.5 overflow-hidden bg-primary/15">
        <div
          className={cn(
            "h-full bg-primary transition-[width] duration-200",
            progress === null && "w-1/3 animate-pulse",
          )}
          style={progress === null ? undefined : { width: `${Math.round(progress * 100)}%` }}
        />
      </div>
      <Skeleton className="aspect-[1/1.414] w-full max-w-2xl rounded-sm shadow-md" />
      <p className="absolute top-1/2 flex -translate-y-1/2 items-center gap-2 rounded-full bg-popover px-4 py-2 text-sm text-popover-foreground shadow-md">
        <Spinner className="size-4" aria-hidden />
        {progress === null ? "Abrindo o PDF…" : `Abrindo o PDF… ${Math.round(progress * 100)}%`}
      </p>
    </div>
  );
}

export function PdfPasswordForm({
  wrong,
  onSubmit,
}: {
  wrong: boolean;
  onSubmit: (password: string) => void;
}) {
  const [password, setPassword] = useState("");
  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (password !== "") onSubmit(password);
  };
  return (
    <div className="absolute inset-0 flex items-center justify-center p-4">
      <form
        onSubmit={submit}
        className="flex w-full max-w-sm flex-col gap-3 rounded-xl border bg-card p-5 text-card-foreground shadow-lg"
      >
        <div className="flex items-center gap-2">
          <LockIcon aria-hidden className="size-5 text-primary" />
          <h3 className="font-heading font-semibold">Este PDF tem senha</h3>
        </div>
        <p className="text-sm text-muted-foreground">Digite a senha do arquivo para ler.</p>
        <Input
          type="password"
          autoFocus
          autoComplete="off"
          value={password}
          onChange={(event) => setPassword(event.target.value)}
          aria-label="Senha do PDF"
          aria-invalid={wrong || undefined}
          aria-describedby={wrong ? "pdf-password-error" : undefined}
        />
        {wrong ? (
          <p id="pdf-password-error" className="text-sm text-destructive">
            Senha incorreta. Tente de novo.
          </p>
        ) : null}
        <Button type="submit" disabled={password === ""}>
          Abrir
        </Button>
      </form>
    </div>
  );
}

const FAILURES: Record<PdfFailure, { title: string; description: string }> = {
  invalid: {
    title: "Não deu para ler este PDF",
    description: "O arquivo parece estar corrompido ou não é um PDF. Tente abrir em outra aba ou baixar.",
  },
  missing: {
    title: "O arquivo não está disponível",
    description: "Ele pode ter sido apagado, ou o link venceu. Feche e abra de novo.",
  },
  network: {
    title: "O PDF não carregou",
    description: "Confira a conexão e tente de novo. Se continuar, abra em outra aba ou baixe o arquivo.",
  },
};

/** O PDF não abriu: o motivo, tentar de novo (quando adianta) e os outros caminhos até o arquivo. */
export function PdfError({
  failure,
  onRetry,
  openHref,
  downloadHref,
}: {
  failure: PdfFailure;
  onRetry: () => void;
  openHref: string | false;
  downloadHref?: string;
}) {
  return (
    <div className="absolute inset-0 flex items-center justify-center overflow-y-auto p-4 [&>*]:w-full [&>*]:max-w-lg">
      <ErrorState
        icon={<FileWarningIcon />}
        title={FAILURES[failure].title}
        description={FAILURES[failure].description}
        onRetry={failure === "invalid" ? undefined : onRetry}
      >
        <div className="flex flex-wrap justify-center gap-2">
          {openHref ? (
            <a
              href={openHref}
              target="_blank"
              rel="noopener noreferrer"
              className={buttonVariants({ variant: "outline" })}
            >
              <ExternalLinkIcon aria-hidden />
              Abrir em outra aba
            </a>
          ) : null}
          {downloadHref ? (
            <a href={downloadHref} className={buttonVariants({ variant: "outline" })}>
              <DownloadIcon aria-hidden />
              Baixar
            </a>
          ) : null}
        </div>
      </ErrorState>
    </div>
  );
}

/** O aviso que flutua no alto do documento: a impressão em preparo, ou que ela não saiu. */
export function PdfNotice({ children, onDismiss }: { children: ReactNode; onDismiss?: () => void }) {
  return (
    <div className="pointer-events-none absolute inset-x-0 top-3 z-20 flex justify-center px-3">
      <p
        role="status"
        className="pointer-events-auto flex max-w-full items-center gap-2 rounded-full border bg-popover py-1.5 pr-2 pl-4 text-sm text-popover-foreground shadow-lg"
      >
        {children}
        {onDismiss ? (
          <Button variant="ghost" size="icon-xs" aria-label="Fechar o aviso" onClick={onDismiss}>
            <XIcon />
          </Button>
        ) : (
          <span className="w-2" />
        )}
      </p>
    </div>
  );
}
