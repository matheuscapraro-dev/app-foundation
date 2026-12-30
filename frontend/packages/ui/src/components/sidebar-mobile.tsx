import * as React from "react";

import {
  Drawer,
  DrawerContent,
  DrawerDescription,
  DrawerHeader,
  DrawerTitle,
} from "@foundation/ui/components/drawer";

type MobileSidebarProps = React.ComponentProps<"div"> & {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  side: "left" | "right";
  /** A largura da gaveta (ex.: "18rem"). */
  width: string;
};

/**
 * A barra lateral no celular: uma gaveta que desliza da lateral e fecha também arrastando com o
 * dedo (por isso `Drawer`, e não `Sheet`). Fica num arquivo próprio, baixado sob demanda por
 * `Sidebar`, para o monitor não pagar pelo código da gaveta.
 */
export function MobileSidebar({
  open,
  onOpenChange,
  side,
  width,
  dir,
  children,
  ...props
}: MobileSidebarProps) {
  return (
    <Drawer open={open} onOpenChange={onOpenChange} swipeDirection={side} {...props}>
      <DrawerContent
        dir={dir}
        data-sidebar="sidebar"
        data-slot="sidebar"
        data-mobile="true"
        className="w-(--sidebar-width) bg-sidebar text-sidebar-foreground"
        style={{ "--sidebar-width": width } as React.CSSProperties}
      >
        <DrawerHeader className="sr-only">
          <DrawerTitle>Menu</DrawerTitle>
          <DrawerDescription>Navegação do aplicativo.</DrawerDescription>
        </DrawerHeader>
        <div className="flex h-full w-full min-w-0 flex-col">{children}</div>
      </DrawerContent>
    </Drawer>
  );
}
