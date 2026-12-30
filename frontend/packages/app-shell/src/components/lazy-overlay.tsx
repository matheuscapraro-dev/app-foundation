import { lazy, Suspense, useState, type ComponentType } from "react";

/**
 * Um diálogo (ou gaveta, ou paleta) cujo código só é baixado na primeira vez que abre. Depois disso
 * ele continua montado, para abrir e fechar na hora e animar a saída. É o jeito padrão de pôr um
 * formulário ou uma tela pesada atrás de um botão sem engordar a tela que tem o botão.
 *
 * `preload` adianta o download; ligue no `onPointerEnter` e no `onFocus` de quem abre.
 */
export function lazyOverlay<Props extends { open: boolean }>(load: () => Promise<ComponentType<Props>>) {
  // O TypeScript não relaciona o componente preguiçoso às props genéricas; a conversão é segura
  // porque `load` devolve exatamente um componente dessas props.
  const Loaded = lazy(async () => ({ default: await load() })) as unknown as ComponentType<Props>;

  function LazyOverlay(props: Props) {
    const [wanted, setWanted] = useState(false);

    if (props.open && !wanted) {
      setWanted(true);
    }

    return wanted ? (
      <Suspense fallback={null}>
        <Loaded {...props} />
      </Suspense>
    ) : null;
  }

  // Falha no adiantamento não é erro: ao abrir de verdade o download é tentado de novo.
  const preload = () => void load().catch(() => undefined);

  return Object.assign(LazyOverlay, { preload });
}
