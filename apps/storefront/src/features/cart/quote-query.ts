import type { StorefrontSchemas } from '@demo/api-client/storefront';
import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { read, storefront } from '../../shared/api';
import type { CartLine } from './cart-store';

export type Quote = StorefrontSchemas['QuoteResponse'];
export type QuoteLine = StorefrontSchemas['QuoteLineResponse'];
export type OrderType = StorefrontSchemas['OrderType'];
export type Tip = StorefrontSchemas['CartTipRequest'];

/** The cart as the API takes it. */
export const cartRequest = (orderType: OrderType, cart: CartLine[], tip: Tip | null = null) => ({
  orderType,
  lines: cart.map(({ menuItemId, quantity, optionIds }) => ({ menuItemId, quantity, optionIds })),
  ...(tip ? { tip } : {}),
});

/** A quote with the prices of the cart's lines by their key. */
export const pricedCart = (cart: CartLine[], quote: Quote) => ({
  quote,
  byKey: new Map(cart.map(({ key }, index) => [key, quote.lines[index]])),
});

/** What the cart costs now. The last answer stays while the next is asked for. */
export function quoteQuery(
  storeSlug: string,
  orderType: OrderType,
  cart: CartLine[],
  tip: Tip | null = null,
) {
  const body = cartRequest(orderType, cart, tip);
  return queryOptions({
    queryKey: ['quote', storeSlug, body],
    queryFn: async () =>
      pricedCart(
        cart,
        read(
          await storefront.POST('/api/storefront/{storeSlug}/quote', {
            params: { path: { storeSlug } },
            body,
          }),
        ),
      ),
    enabled: cart.length > 0,
    placeholderData: keepPreviousData,
    refetchInterval: ({ state }) => (state.data ? 60_000 : false),
  });
}
