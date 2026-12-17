import { Dialog as BaseDialog } from '@base-ui/react/dialog';
import type { ReactNode } from 'react';

function Popup({ children }: { children: ReactNode }) {
  return (
    <BaseDialog.Portal>
      <BaseDialog.Backdrop className="fixed inset-0 bg-zinc-950/40" />
      <BaseDialog.Popup className="bg-background fixed top-1/2 left-1/2 flex w-[calc(100%-2rem)] max-w-md -translate-x-1/2 -translate-y-1/2 flex-col gap-4 rounded-xl p-6 shadow-xl">
        {children}
      </BaseDialog.Popup>
    </BaseDialog.Portal>
  );
}

function Title({ children }: { children: ReactNode }) {
  return <BaseDialog.Title className="text-lg font-semibold">{children}</BaseDialog.Title>;
}

function Description({ children }: { children: ReactNode }) {
  return (
    <BaseDialog.Description className="text-muted-foreground text-sm">
      {children}
    </BaseDialog.Description>
  );
}

/** A modal dialog on Base UI: focus is trapped while open and returns to the trigger on close. */
export const Dialog = {
  Root: BaseDialog.Root,
  Trigger: BaseDialog.Trigger,
  Close: BaseDialog.Close,
  Popup,
  Title,
  Description,
};
