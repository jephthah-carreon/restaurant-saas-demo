import {
  fieldErrors,
  isProblem,
  problemMessage,
  unreachableMessage,
} from '@demo/api-client/problems';
import { useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { platformSessionKey } from '../../shared/session';
import { useStepUp } from '../../shared/step-up';
import { supportSessionsQuery } from './support-query';

/**
 * Runs a write to support sessions, reads the open ones again and moves focus to the `status` line, which says what
 * was done. A refusal ends up in `message`; an ended admin session goes to sign-in.
 */
export function useSupportWrite() {
  const queryClient = useQueryClient();
  const stepUp = useStepUp();
  const status = useRef<HTMLParagraphElement>(null);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState('');

  async function run(
    write: () => Promise<{ response: Response; error?: unknown }>,
    { done, fallback }: { done: string; fallback: string },
  ): Promise<boolean> {
    setBusy(true);
    setMessage(null);
    setAnnouncement('');
    try {
      const { response, error } = await stepUp(write);
      if (response.status === 401) {
        queryClient.setQueryData(platformSessionKey, null);
        return false;
      }

      if (isProblem(error, 'auth.step_up_required')) {
        return false;
      }

      await queryClient.invalidateQueries({ queryKey: supportSessionsQuery().queryKey });
      if (!response.ok) {
        setMessage(fieldErrors(error).reason ?? problemMessage(response, error, fallback));
        return false;
      }

      setAnnouncement(done);
      status.current?.focus();
      return true;
    } catch {
      setMessage(unreachableMessage);
      return false;
    } finally {
      setBusy(false);
    }
  }

  return { run, busy, message, announcement, status };
}
