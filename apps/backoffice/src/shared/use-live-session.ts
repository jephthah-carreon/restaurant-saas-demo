import { whenLoaded } from '@demo/ui/lib/realtime/when-loaded';
import { useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useEffect, useRef } from 'react';
import { sessionKey } from './session';

/**
 * Asks again who the member is when that may have changed, and when they can do something else by now, checks the page
 * and reads everything on it again.
 */
export function useLiveSession(version: string) {
  const queryClient = useQueryClient();
  const router = useRouter();
  const shown = useRef(version);

  useEffect(
    () =>
      whenLoaded(async () => {
        const { watchAccess } = await import('../lib/realtime/live-updates');
        return watchAccess(() => void queryClient.invalidateQueries({ queryKey: sessionKey }));
      }),
    [queryClient],
  );

  useEffect(() => {
    if (shown.current === version) {
      return;
    }

    shown.current = version;
    void queryClient.invalidateQueries({
      predicate: ({ queryKey }) => queryKey[0] !== sessionKey[0],
    });
    void router.invalidate();
  }, [queryClient, router, version]);
}
