import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import type { ComponentProps, ReactNode } from 'react';

/** A button whose action can't be undone, so it asks first. */
export function ConfirmButton({
  title,
  description,
  onConfirm,
  children,
  ...button
}: {
  title: string;
  description: string;
  onConfirm: () => void;
  children: ReactNode;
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
          <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
          <Dialog.Close render={<Button />} onClick={onConfirm}>
            {children}
          </Dialog.Close>
        </div>
      </Dialog.Popup>
    </Dialog.Root>
  );
}
