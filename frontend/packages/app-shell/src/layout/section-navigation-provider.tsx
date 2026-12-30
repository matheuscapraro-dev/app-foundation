import { useLocation } from "@tanstack/react-router";
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import {
  insideSection,
  SectionContext,
  type OpenSection,
  type SectionNavigation,
} from "@foundation/app-shell/layout/section-navigation";

/** Mora no AppLayout: guarda a seção aberta e as últimas telas visitadas, para o "Voltar" da seção. */
export function SectionNavigationProvider({ children }: { children: ReactNode }) {
  const [open, setOpen] = useState<OpenSection | null>(null);
  const href = useLocation({ select: (location) => location.href });
  const visited = useRef<string[]>([]);
  useEffect(() => {
    const list = visited.current;
    if (list.at(-1) !== href) visited.current = [...list.slice(-19), href];
  }, [href]);

  const openSection = useCallback((section: SectionNavigation | null) => {
    setOpen((current) => {
      if (!section) return null;
      const backTo =
        current?.section.root === section.root
          ? current.backTo
          : ([...visited.current].reverse().find((path) => !insideSection(path, section.root)) ?? "/");
      return { section, backTo };
    });
  }, []);

  const value = useMemo(() => ({ open, openSection }), [open, openSection]);
  return <SectionContext value={value}>{children}</SectionContext>;
}
