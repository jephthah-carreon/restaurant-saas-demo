import { fieldErrors, problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { sessionKey, signedOut } from './session';

interface Result {
  response: Response;
  error?: unknown;
}

/**
 * Sends writes one at a time and holds what to tell the person when one is refused. An ended session is forgotten, which
 * sends the page to sign-in. `onRefused` runs after any other refusal, and when no answer
 * came, for a page whose data may be out of date.
 */
export function useWrite({ onRefused }: { onRefused?: () => void } = {}) {
  const queryClient = useQueryClient();
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string>();

  /** The result once accepted, or `undefined` when it was refused; `fallback` is shown when the refusal has no text,
   * `explain` can give a better one than the refusal's own. */
  async function run<T extends Result>(
    write: () => Promise<T>,
    fallback: string,
    explain?: (refusal: unknown) => string | undefined,
  ): Promise<T | undefined> {
    setBusy(true);
    setMessage(undefined);
    try {
      const result = await write();
      if (result.response.ok) {
        return result;
      }

      if (result.response.status === 401) {
        queryClient.setQueryData(sessionKey, signedOut);
      } else {
        setMessage(
          explain?.(result.error) ??
            Object.values(fieldErrors(result.error))[0] ??
            problemMessage(result.response, result.error, fallback),
        );
        onRefused?.();
      }
    } catch {
      setMessage(unreachableMessage);
      onRefused?.();
    } finally {
      setBusy(false);
    }

    return undefined;
  }

  return { run, busy, message, setMessage };
}
