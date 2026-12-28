import type { StorefrontSchemas } from '@demo/api-client/storefront';
import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { read, storefront } from '../../shared/api';
import { openOrder, unansweredAttempt } from '../checkout/placed-order';
import type { CartLine } from './cart-store';

export type Quote = StorefrontSchemas['QuoteResponse'];
export type QuoteLine = StorefrontSchemas['QuoteLineResponse'];
export type OrderType = StorefrontSchemas['OrderType'];
export type Tip = StorefrontSchemas['CartTipRequest'];

/** What a customer adds to the cart at checkout. */
export interface Extras {
  tip: Tip | null;
  promoCode: string | null;
}

const noExtras: Extras = { tip: null, promoCode: null };

/** The cart as the API takes it. */
export const cartRequest = (
  orderType: OrderType,
  cart: CartLine[],
  { tip, promoCode }: Extras = noExtras,
) => ({
  orderType,
  lines: cart.map(({ menuItemId, quantity, optionIds, parts }) => ({
    menuItemId,
    quantity,
    optionIds,
    ...(parts ? { parts } : {}),
  })),
  ...(tip ? { tip } : {}),
  ...(promoCode ? { promoCode } : {}),
});

/** A quote with the prices of the cart's lines by their key. */
export const pricedCart = (cart: CartLine[], quote: Quote) => ({
  quote,
  byKey: new Map(cart.map(({ key }, index) => [key, quote.lines[index]])),
});

/** The choices, and under them each part of a combo with its own. */
export const detailsOf = ({ options, parts }: QuoteLine) =>
  [options, ...parts.map((part) => [part, ...part.options])]
    .map((names) => names.map(({ name }) => name).join(', '))
    .filter((text) => text !== '');

/** What the cart costs now. The last answer stays while the next is asked for. */
export function quoteQuery(
  storeSlug: string,
  orderType: OrderType,
  cart: CartLine[],
  extras: Extras = noExtras,
) {
  const body = cartRequest(orderType, cart, extras);
  return queryOptions({
    queryKey: ['quote', storeSlug, body],
    queryFn: async () =>
      pricedCart(
        cart,
        read(
          await storefront.POST('/api/storefront/{storeSlug}/quote', {
            params: { path: { storeSlug } },
            // The use of the code that their own unpaid order holds is theirs to use again.
            body: body.promoCode
              ? {
                  ...body,
                  replaces: openOrder(storeSlug)?.token ?? null,
                  attempt: unansweredAttempt(storeSlug),
                }
              : body,
          }),
        ),
      ),
    enabled: cart.length > 0,
    placeholderData: keepPreviousData,
    refetchInterval: ({ state }) => (state.data ? 60_000 : false),
  });
}
