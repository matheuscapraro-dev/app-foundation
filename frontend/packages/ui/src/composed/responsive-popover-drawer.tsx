import type { ReactElement, ReactNode } from "react";
import { Button } from "@foundation/ui/components/button";
import {
  Drawer,
  DrawerClose,
  DrawerContent,
  DrawerFooter,
  DrawerHeader,
  DrawerTitle,
  DrawerTrigger,
} from "@foundation/ui/components/drawer";

export type PopoverDrawerProps = {
  trigger: ReactElement;
  triggerContent: ReactNode;
  title: string;
  doneLabel: string;
  children: ReactNode;
};

/** A forma de celular do `ResponsivePopover`: gaveta de baixo, com alça e um botão que fecha. */
export function PopoverDrawer({ trigger, triggerContent, title, doneLabel, children }: PopoverDrawerProps) {
  return (
    <Drawer showSwipeHandle>
      <DrawerTrigger render={trigger}>{triggerContent}</DrawerTrigger>
      <DrawerContent>
        <DrawerHeader className="pt-1">
          <DrawerTitle>{title}</DrawerTitle>
        </DrawerHeader>
        <div className="min-h-0 flex-1 overflow-y-auto overscroll-contain p-4">{children}</div>
        <DrawerFooter className="border-t pt-4 pb-[max(1rem,env(safe-area-inset-bottom))]">
          <DrawerClose render={<Button />}>{doneLabel}</DrawerClose>
        </DrawerFooter>
      </DrawerContent>
    </Drawer>
  );
}
