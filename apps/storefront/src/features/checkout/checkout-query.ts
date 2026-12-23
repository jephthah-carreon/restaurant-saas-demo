import type { StorefrontSchemas } from '@demo/api-client/storefront';
import { queryOptions } from '@tanstack/react-query';
import { readOrNull, storefront } from '../../shared/api';

export type CheckoutOptions = StorefrontSchemas['CheckoutOptionsResponse'];

/** What a customer can choose at checkout. Pickup times fill up while the page is open. */
export function checkoutQuery(storeSlug: string) {
  return queryOptions({
    queryKey: ['checkout', storeSlug],
    queryFn: async () =>
      readOrNull(
        await storefront.GET('/api/storefront/{storeSlug}/checkout', {
          params: { path: { storeSlug } },
        }),
      ),
    refetchInterval: ({ state }) => (state.data ? 60_000 : false),
  });
}
