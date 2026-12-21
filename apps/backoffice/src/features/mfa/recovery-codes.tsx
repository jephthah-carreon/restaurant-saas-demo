import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { useQueryClient } from '@tanstack/react-query';
import { useBlocker } from '@tanstack/react-router';
import { useRef } from 'react';
import { sessionKey, type Session } from '../../shared/session';

const focusOnMount = (element: HTMLElement | null) => element?.focus();

/**
 * New recovery codes; the API never returns them again, so leaving the page before they are saved asks first. A session
 * that ended still goes to sign-in.
 */
export function RecoveryCodes({ codes, onSaved }: { codes: string[]; onSaved: () => void }) {
  const queryClient = useQueryClient();
  const saved = useRef(false);
  const leaving = useBlocker({
    shouldBlockFn: () =>
      !saved.current && queryClient.getQueryData<Session>(sessionKey)?.state !== 'signed-out',
    enableBeforeUnload: () => !saved.current,
    withResolver: true,
  });

  return (
    <div className="flex flex-col gap-4">
      <p ref={focusOnMount} tabIndex={-1} className="outline-none">
        Save these recovery codes somewhere safe: each one signs you in once if you lose your other
        method. They won't be shown again.
      </p>
      <ul
        aria-label="Recovery codes"
        className="bg-muted grid grid-cols-2 gap-2 rounded-md p-4 font-mono text-sm"
      >
        {codes.map((code) => (
          <li key={code}>{code}</li>
        ))}
      </ul>
      <Button
        onClick={() => {
          saved.current = true;
          onSaved();
        }}
        className="self-start"
      >
        I've saved them
      </Button>
      <Dialog.Root
        open={leaving.status === 'blocked'}
        onOpenChange={(open) => {
          if (!open) {
            leaving.reset?.();
          }
        }}
      >
        <Dialog.Popup>
          <Dialog.Title>Leave without saving your recovery codes?</Dialog.Title>
          <Dialog.Description>They won't be shown again.</Dialog.Description>
          <div className="flex justify-end gap-3">
            <Dialog.Close render={<Button />}>Stay</Dialog.Close>
            <Button variant="ghost" onClick={() => leaving.proceed?.()}>
              Leave
            </Button>
          </div>
        </Dialog.Popup>
      </Dialog.Root>
    </div>
  );
}
