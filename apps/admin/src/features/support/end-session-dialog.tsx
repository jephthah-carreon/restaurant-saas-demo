import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import type { RefObject } from 'react';
import type { SupportSession } from './support-query';

interface EndSessionDialogProps {
  session: SupportSession | undefined;
  onEnd: (session: SupportSession) => void;
  onClose: () => void;
  finalFocus: RefObject<HTMLElement | null>;
}

/** Asks before ending a session the back office's banner sent here; a link alone never ends one. */
export function EndSessionDialog({ session, onEnd, onClose, finalFocus }: EndSessionDialogProps) {
  return (
    <Dialog.Root open={session !== undefined} onOpenChange={(open) => (open ? null : onClose())}>
      <Dialog.Popup finalFocus={finalFocus}>
        <Dialog.Title>End your support session in {session?.tenantName}?</Dialog.Title>
        <Dialog.Description>
          You leave its back office, and the restaurant gets a notice of what the session did.
        </Dialog.Description>
        <div className="flex justify-end gap-3">
          <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
          <Button
            onClick={() => {
              if (session) {
                onClose();
                onEnd(session);
              }
            }}
          >
            End session
          </Button>
        </div>
      </Dialog.Popup>
    </Dialog.Root>
  );
}
