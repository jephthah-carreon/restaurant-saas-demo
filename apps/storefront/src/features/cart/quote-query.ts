import type { StorefrontSchemas } from '@demo/api-client/storefront';
import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { read, storefront } from '../../shared/api';
import type { CartLine } from './cart-store';

export type Quote = StorefrontSchemas['QuoteResponse'];
export type QuoteLine = StorefrontSchemas['QuoteLineResponse'];
export type OrderType = StorefrontSchemas['OrderType'];

/** What the cart costs now, with the prices of its lines by their key. The last answer stays while the next is asked for. */
export function quoteQuery(storeSlug: string, orderType: OrderType, cart: CartLine[]) {
  const lines = cart.map(({ menuItemId, quantity, optionIds }) => ({
    menuItemId,
    quantity,
    optionIds,
  }));
  return queryOptions({
    queryKey: ['quote', storeSlug, orderType, lines],
    queryFn: async () => {
      const quote = read(
        await storefront.POST('/api/storefront/{storeSlug}/quote', {
          params: { path: { storeSlug } },
          body: { orderType, lines },
        }),
      );
      return { quote, byKey: new Map(cart.map(({ key }, index) => [key, quote.lines[index]])) };
    },
    enabled: cart.length > 0,
    placeholderData: keepPreviousData,
    refetchInterval: ({ state }) => (state.data ? 60_000 : false),
  });
}
