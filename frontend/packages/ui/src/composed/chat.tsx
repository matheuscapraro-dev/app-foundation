import { ReplyIcon } from "lucide-react";
import { useRef, useState, type ComponentProps, type ReactNode, type TouchEvent } from "react";
import { cn } from "@foundation/ui/lib/utils";

/**
 * As peças de um chat que não sabem o que é uma conversa: o fundo, a lista de mensagens (uma região
 * que o leitor de tela acompanha), os separadores de dia e de não lidas e a bolha. Quem usa decide o
 * conteúdo, o lado e o rodapé (hora, estado de entrega); a bolha só cuida da forma, com a cara que
 * todo mundo conhece do WhatsApp: verde de um lado, branco do outro, a ponta na primeira de uma
 * sequência e a hora no canto do texto.
 */
export function ChatWallpaper({ className, ...props }: ComponentProps<"div">) {
  return <div data-slot="chat-wallpaper" className={cn("chat-wallpaper", className)} {...props} />;
}

export function ChatLog({ label, className, ...props }: ComponentProps<"ol"> & { label: string }) {
  return (
    <ol
      role="log"
      aria-label={label}
      aria-live="polite"
      data-slot="chat-log"
      className={cn("flex flex-col", className)}
      {...props}
    />
  );
}

/** O dia das mensagens que vêm em seguida ("Hoje", "Ontem", "3 de out."). */
export function ChatDayDivider({ children }: { children: ReactNode }) {
  return (
    <li data-slot="chat-day" className="sticky top-1 z-10 my-2 flex justify-center">
      <span className="rounded-lg bg-chat-incoming px-3 py-1 text-xs font-medium text-muted-foreground shadow-xs">
        {children}
      </span>
    </li>
  );
}

/** Onde começam as mensagens que a pessoa ainda não tinha visto ("3 mensagens não lidas"). */
export function ChatUnreadDivider({ children, ...props }: ComponentProps<"li">) {
  return (
    <li data-slot="chat-unread" className="my-2 flex justify-center bg-background/60 py-1" {...props}>
      <span className="rounded-full bg-chat-incoming px-3 py-0.5 text-xs font-medium text-foreground shadow-xs">
        {children}
      </span>
    </li>
  );
}

/** Quanto arrastar a bolha para o lado, no toque, para responder. */
const SWIPE_TRIGGER_PX = 56;
const SWIPE_MAX_PX = 72;

type ChatBubbleProps = Omit<ComponentProps<"li">, "children"> & {
  /** "end" é quem escreve deste lado (a empresa); "start", o outro lado. */
  side: "start" | "end";
  /** Destaca a bolha: falhou ao enviar, ou foi apagada por quem mandou. */
  tone?: "default" | "destructive" | "faded";
  /** A primeira de uma sequência do mesmo lado: ganha a ponta e um respiro acima. */
  tail?: boolean;
  /** Quem escreveu, quando vale dizer (várias pessoas do mesmo lado). */
  author?: ReactNode;
  /** A mensagem citada, acima do texto. */
  quote?: ReactNode;
  /** Ir até a mensagem citada. */
  onQuoteClick?: () => void;
  /** O que fica no canto de baixo: hora e estado de entrega. */
  meta?: ReactNode;
  /** O espaço que o rodapé ocupa no fim do texto, para a hora não cobrir a última palavra. */
  metaSpace?: string;
  /** O rodapé por cima da mídia (foto ou vídeo sem legenda), com fundo escuro. */
  metaOverlay?: boolean;
  /** Uma marca sobre a borda (a reação a esta mensagem). */
  badge?: ReactNode;
  /** Ações da mensagem (responder, menu), visíveis ao passar o mouse ou focar. */
  actions?: ReactNode;
  /** Piscar a bolha (quem chegou nela por uma citação). */
  highlighted?: boolean;
  /** Arrastar a bolha para o lado, no toque, responde a ela. */
  onSwipe?: () => void;
  children: ReactNode;
};

export function ChatBubble({
  side,
  tone = "default",
  tail = true,
  author,
  quote,
  onQuoteClick,
  meta,
  metaSpace = "3.25rem",
  metaOverlay = false,
  badge,
  actions,
  highlighted = false,
  onSwipe,
  className,
  children,
  ...props
}: ChatBubbleProps) {
  const swipe = useSwipe(onSwipe);
  const end = side === "end";

  return (
    <li
      data-slot="chat-bubble"
      data-side={side}
      data-highlighted={highlighted || undefined}
      className={cn(
        // A mensagem nova surge subindo um pouco; só opacidade e deslocamento, para a rolagem (que
        // mede a altura antes de pintar) não se perder.
        "group/bubble relative flex items-center gap-1 transition-[opacity,translate] duration-(--duration-normal) starting:translate-y-1 starting:opacity-0",
        end ? "flex-row-reverse" : "flex-row",
        tail ? "mt-2 first:mt-0" : "mt-0.5",
        badge ? "mb-3" : undefined,
        className,
      )}
      {...props}
    >
      {onSwipe && swipe.offset > 0 ? (
        <span
          aria-hidden
          className="absolute top-1/2 left-0 flex size-8 -translate-y-1/2 items-center justify-center rounded-full bg-background/80 text-muted-foreground shadow-xs"
          style={{ opacity: Math.min(1, swipe.offset / SWIPE_TRIGGER_PX) }}
        >
          <ReplyIcon className="size-4" />
        </span>
      ) : null}
      <div
        {...swipe.handlers}
        style={swipe.offset ? { transform: `translateX(${swipe.offset}px)` } : undefined}
        className={cn(
          "relative max-w-[min(85%,36rem)] rounded-lg px-2 pt-1.5 pb-2 text-sm text-foreground shadow-xs transition-[box-shadow,transform] duration-200 ease-out",
          end ? "bg-chat-outgoing" : "bg-chat-incoming",
          tail && (end ? "rounded-tr-none" : "rounded-tl-none"),
          tone === "destructive" && "ring-1 ring-destructive/60",
          tone === "faded" && "opacity-70",
          highlighted && "ring-2 ring-primary/70",
          metaOverlay && "p-1",
        )}
      >
        {tail ? (
          <span
            aria-hidden
            className={cn(
              "absolute top-0 size-2",
              end
                ? "-right-2 bg-chat-outgoing [clip-path:polygon(0_0,100%_0,0_100%)]"
                : "-left-2 bg-chat-incoming [clip-path:polygon(0_0,100%_0,100%_100%)]",
            )}
          />
        ) : null}
        {author ? (
          <div className={cn("mb-0.5 text-xs font-medium text-primary", metaOverlay && "px-1 pt-0.5")}>
            {author}
          </div>
        ) : null}
        {quote ? <Quote onClick={onQuoteClick}>{quote}</Quote> : null}
        <div className="min-w-0 break-words whitespace-pre-wrap">
          {children}
          {meta && !metaOverlay ? (
            <span aria-hidden className="inline-block h-3" style={{ width: metaSpace }} />
          ) : null}
        </div>
        {meta ? (
          <div
            className={cn(
              "absolute flex items-center gap-1 text-[0.6875rem] leading-none whitespace-nowrap",
              metaOverlay
                ? "right-2.5 bottom-2.5 rounded-full bg-foreground/55 px-1.5 py-1 text-background"
                : "right-2 bottom-1.5 text-muted-foreground",
            )}
          >
            {meta}
          </div>
        ) : null}
        {badge ? (
          <span
            className={cn(
              "absolute -bottom-3.5 rounded-full border bg-background px-1.5 py-0.5 text-sm leading-none shadow-xs",
              end ? "right-3" : "left-3",
            )}
          >
            {badge}
          </span>
        ) : null}
      </div>
      {actions ? (
        <div className="flex shrink-0 opacity-0 transition-opacity group-focus-within/bubble:opacity-100 group-hover/bubble:opacity-100 pointer-coarse:opacity-100">
          {actions}
        </div>
      ) : null}
    </li>
  );
}

function Quote({ children, onClick }: { children: ReactNode; onClick?: () => void }) {
  const className =
    "mb-1 block w-full rounded-md border-l-4 border-primary/70 bg-foreground/5 px-2 py-1 text-left text-xs text-muted-foreground";
  return onClick ? (
    <button
      type="button"
      onClick={onClick}
      aria-label="Ir para a mensagem citada"
      className={cn(className, "transition-colors hover:bg-foreground/10")}
    >
      {children}
    </button>
  ) : (
    <div className={className}>{children}</div>
  );
}

/** Arrastar com o dedo para a direita: a bolha acompanha e, passando do ponto, chama a ação. */
function useSwipe(onSwipe: (() => void) | undefined) {
  const start = useRef<{ x: number; y: number } | null>(null);
  const [offset, setOffset] = useState(0);

  if (!onSwipe) {
    return { offset: 0, handlers: {} };
  }

  const handlers = {
    onTouchStart: (event: TouchEvent) => {
      const touch = event.touches[0]!;
      start.current = { x: touch.clientX, y: touch.clientY };
    },
    onTouchMove: (event: TouchEvent) => {
      if (!start.current) {
        return;
      }
      const touch = event.touches[0]!;
      const dx = touch.clientX - start.current.x;
      const dy = Math.abs(touch.clientY - start.current.y);
      // Rolar o chat (movimento vertical) não é arrastar a bolha.
      if (dy > Math.abs(dx)) {
        start.current = null;
        setOffset(0);
        return;
      }
      setOffset(Math.max(0, Math.min(SWIPE_MAX_PX, dx)));
    },
    onTouchEnd: () => {
      if (offset >= SWIPE_TRIGGER_PX) {
        onSwipe();
      }
      start.current = null;
      setOffset(0);
    },
  };
  return { offset, handlers };
}
