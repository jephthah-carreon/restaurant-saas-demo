import { whenLoaded } from '@demo/ui/lib/realtime/when-loaded';
import { useQueryClient } from '@tanstack/react-query';
import { useMatches } from '@tanstack/react-router';
import { useEffect } from 'react';

/** Reads what the page shows of a store, or the list of stores, again when it changes. */
export function useLiveMenu() {
  const queryClient = useQueryClient();
  const storeSlug = useMatches({
    select: (matches) => {
      const match = matches.at(-1);
      return match && 'storeSlug' in match.params ? match.params.storeSlug : undefined;
    },
  });
  const isList = useMatches({ select: (matches) => matches.at(-1)?.routeId === '/' });

  useEffect(() => {
    if (storeSlug === undefined && !isList) {
      return;
    }

    return whenLoaded(async () => {
      const { watchMenu } = await import('../../lib/realtime/live-menu');
      return watchMenu(storeSlug ?? null, () => {
        void queryClient.invalidateQueries({
          predicate: ({ queryKey: [name, slug] }) =>
            storeSlug === undefined
              ? name === 'stores'
              : slug === storeSlug && (name === 'menu' || name === 'quote' || name === 'checkout'),
        });
      });
    });
  }, [queryClient, storeSlug, isList]);
}
