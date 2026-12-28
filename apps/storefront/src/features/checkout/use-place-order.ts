import { problemCode } from '@demo/api-client/errors';
import { fieldErrors, problemMessage, unreachableMessage } from '@demo/api-client/problems';
import type { StorefrontSchemas } from '@demo/api-client/storefront';
import { useRef } from 'react';
import { storefront } from '../../shared/api';
import type { CartLine } from '../cart/cart-store';
import type { Quote } from '../cart/quote-query';
import { usePayment, type PaymentResult } from '../../lib/payments/payment';
import {
  askPayment,
  forgetAttempt,
  openOrder,
  rememberAttempt,
  rememberSecret,
  saveOrder,
  unansweredAttempt,
  type PlacedOrder,
} from './placed-order';

type OrderBody = Omit<StorefrontSchemas['PlaceOrderRequest'], 'replaces' | 'replacesAttempt'>;

/** Why nothing was paid, or not yet. */
export interface Refusal {
  message: string;
  fields?: Record<string, string>;
  /** The cart's price now, when the server answered with it. */
  quote?: Quote;
  reason?: 'totalChanged' | 'notOrderable' | 'pickupTimeGone' | 'tableCodeInvalid';
}

export const lostWhilePaying =
  'The connection was lost while you paid. This page keeps checking whether you did. You can also pay again: you are never charged twice for this order.';

/**
 * Orders and pays. An order that isn't paid yet is paid again as it is, and one the customer changed takes its place,
 * so there is never more than one to pay.
 */
export function usePlaceOrder(
  storeSlug: string,
  {
    onResult,
    onUnsure,
  }: {
    /** The provider said where the order's payment is. */
    onResult: (order: PlacedOrder, result: PaymentResult) => void;
    /** The answer was lost, so the order may be paid. */
    onUnsure: (order: PlacedOrder) => void;
  },
) {
  const { actions } = usePayment();
  /** What was last sent, so that a request whose answer was lost is sent again as the same one. */
  const sent = useRef<{ text: string; key: string; replacesAttempt: string | null }>(null);
  const placed = useRef<{ text: string; order: PlacedOrder }>(null);

  /** Whether the payment is made or on its way. */
  function settle(order: PlacedOrder, result: PaymentResult) {
    onResult(order, result);
    if (result.state === 'cancelled') {
      placed.current = null;
      sent.current = null;
    }

    return result.state === 'paid' || result.state === 'processing';
  }

  async function place(body: OrderBody, cart: CartLine[]): Promise<PlacedOrder | Refusal | null> {
    const text = JSON.stringify(body);
    if (placed.current?.text === text) {
      return placed.current.order;
    }

    const earlier = openOrder(storeSlug);
    const request = { ...body, replaces: earlier?.token ?? null };
    const requestText = JSON.stringify(request);
    if (sent.current?.text !== requestText) {
      sent.current = {
        text: requestText,
        key: crypto.randomUUID(),
        replacesAttempt: unansweredAttempt(storeSlug),
      };
    }

    const { key, replacesAttempt } = sent.current;
    rememberAttempt(storeSlug, key);
    const { data, error, response } = await storefront.POST('/api/storefront/{storeSlug}/orders', {
      params: { path: { storeSlug }, header: { 'Idempotency-Key': key } },
      body: { ...request, replacesAttempt },
    });
    if (data) {
      forgetAttempt(storeSlug);
      const { number, token, total, payment } = data;
      const order = {
        number,
        token,
        total,
        state: 'open',
        cart,
      } as const;
      rememberSecret(order, payment.clientSecret);
      saveOrder(storeSlug, order);
      placed.current = { text, order };
      return order;
    }

    if (
      replacesAttempt &&
      (response.status < 500 || problemCode(error) === 'checkout.payment_unavailable')
    ) {
      // This one was refused, so the one before it may still be there.
      rememberAttempt(storeSlug, replacesAttempt);
    }

    if (problemCode(error) === 'checkout.already_paid' && earlier) {
      const now = await askPayment(storeSlug, earlier, actions.check);
      return settle(earlier, now)
        ? null
        : { message: 'Your earlier order is still being paid. Wait a moment, then try again.' };
    }

    return refusalOf(response, error);
  }

  /** Answers why the order isn't paid; null once it is, or is on its way. */
  async function payFor(body: OrderBody, cart: CartLine[]): Promise<Refusal | null> {
    let order;
    try {
      order = await place(body, cart);
    } catch {
      return { message: unreachableMessage };
    }

    if (order === null || 'message' in order) {
      return order;
    }

    try {
      const result = await askPayment(storeSlug, order, actions.pay);
      if (settle(order, result)) {
        return null;
      }

      return {
        message:
          result.state === 'cancelled'
            ? 'The time to pay ran out, or the store cancelled the order. Nothing was charged. Pay again to order anew.'
            : notPaidMessage(result),
      };
    } catch {
      onUnsure(order);
      return { message: lostWhilePaying };
    }
  }

  return { payFor };
}

/** Why an order that can still be paid isn't. */
export const notPaidMessage = ({ message }: PaymentResult) =>
  `${message ?? 'Your card was declined.'} Nothing was charged. Try again or pay another way.`;

function refusalOf(response: Response, error: unknown): Refusal {
  const quote = quoteOf(error);
  const message = problemMessage(response, error, 'Couldn’t place the order. Try again.');
  switch (problemCode(error)) {
    case 'checkout.total_changed':
      return { message, reason: 'totalChanged', ...quote };
    case 'checkout.not_orderable':
      return { message: 'Nothing was charged.', reason: 'notOrderable', ...quote };
    case 'checkout.pickup_time_gone':
      return { message, reason: 'pickupTimeGone' };
    case 'checkout.table_code_invalid':
      return {
        message:
          'This table’s code no longer works, and nothing was charged. Scan the code on your table again.',
        reason: 'tableCodeInvalid',
      };
    default:
      return { message, fields: fieldErrors(error) };
  }
}

function quoteOf(error: unknown) {
  return typeof error === 'object' && error !== null && 'quote' in error
    ? { quote: error.quote as Quote }
    : {};
}
