import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import type { ComponentProps, ReactNode } from 'react';

/** A button whose action can't be undone, so it asks first; `confirm` is the dialog's own button, by default the same text,
 * and `keep` the one that leaves things as they are. */
export function ConfirmButton({
  title,
  description,
  onConfirm,
  children,
  confirm = children,
  keep = 'Cancel',
  ...button
}: {
  title: string;
  description: string;
  onConfirm: () => void;
  children: ReactNode;
  confirm?: ReactNode;
  keep?: string;
} & Omit<ComponentProps<typeof Button>, 'onClick' | 'title'>) {
  return (
    <Dialog.Root>
      <Dialog.Trigger render={<Button variant="secondary" focusableWhenDisabled {...button} />}>
        {children}
      </Dialog.Trigger>
      <Dialog.Popup>
        <Dialog.Title>{title}</Dialog.Title>
        <Dialog.Description>{description}</Dialog.Description>
        <div className="flex justify-end gap-3">
          <Dialog.Close render={<Button variant="ghost" />}>{keep}</Dialog.Close>
          <Dialog.Close render={<Button />} onClick={onConfirm}>
            {confirm}
          </Dialog.Close>
        </div>
      </Dialog.Popup>
    </Dialog.Root>
  );
}
