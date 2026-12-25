import { Banner } from '@demo/ui/banner';
import { Dialog } from '@demo/ui/dialog';
import { useQueryClient, type QueryKey } from '@tanstack/react-query';
import { useCallback, useRef, useState, type ReactNode } from 'react';
import { savingKey } from './use-save';
import { useWrite } from './use-write';

/**
 * What pages of rows to change share: one form dialog at a time, writes that hold the buttons until the page shows them,
 * and where the outcome is said. `refreshes` is what to read again after a change. `feedback` goes above the list, `dialog` wraps the form `opened` asks for.
 */
export function useChanges<TOpened>(refreshes: QueryKey) {
  const queryClient = useQueryClient();
  const status = useRef<HTMLParagraphElement>(null);
  const focusOnClose = useRef<HTMLElement | null>(null);
  const [announcement, setAnnouncement] = useState('');
  const [opened, setOpened] = useState<TOpened | null>(null);
  const refresh = () => queryClient.invalidateQueries({ queryKey: refreshes });
  const { run, busy, message, setMessage } = useWrite({ onRefused: () => void refresh() });

  // The same one at every render, for columns that are made once: a cell that is made again loses its button, and the focus.
  const open = useCallback((next: TOpened) => {
    const opener = document.activeElement;
    focusOnClose.current = opener instanceof HTMLElement ? opener : null;
    setOpened(next);
  }, []);

  /** Says what happened and moves there, for when the button that was pressed is gone. */
  function announce(text: string) {
    setMessage(undefined);
    setAnnouncement(text);
    status.current?.focus();
  }

  /** Shows what a form saved, and only then closes its dialog. */
  async function done(text: string) {
    await refresh();
    focusOnClose.current = status.current;
    setOpened(null);
    announce(text);
  }

  /** Sends a change and holds the page's buttons until the page shows it, so the next one starts from fresh versions. */
  function change<T extends { response: Response; error?: unknown }>(
    send: () => Promise<T>,
    fallback: string,
    explain?: (refusal: unknown) => string | undefined,
  ) {
    return run(
      async () => {
        const result = await send();
        if (result.response.ok) {
          await refresh();
        }

        return result;
      },
      fallback,
      explain,
    );
  }

  const feedback = (
    <>
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {announcement}
      </p>
      {message ? (
        <div className="sticky top-2 z-10">
          <Banner.Danger>{message}</Banner.Danger>
        </div>
      ) : null}
    </>
  );

  const dialog = (form: ReactNode) => (
    <Dialog.Root
      open={opened !== null}
      // A stray click beside a form would throw away what was typed.
      disablePointerDismissal
      onOpenChange={(next) => {
        if (!next && queryClient.isMutating({ mutationKey: savingKey }) === 0) {
          setOpened(null);
        }
      }}
    >
      <Dialog.Popup // What opened it may be gone by now, such as the button of a row that moved.
        finalFocus={() =>
          focusOnClose.current?.isConnected ? focusOnClose.current : status.current
        }
      >
        {form}
      </Dialog.Popup>
    </Dialog.Root>
  );

  return {
    opened,
    open,
    announce,
    say: setAnnouncement,
    warn: setMessage,
    done,
    change,
    busy,
    feedback,
    dialog,
  };
}
