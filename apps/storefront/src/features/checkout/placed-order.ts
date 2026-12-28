import type { Money } from '@demo/ui/money';
import type { PaymentResult } from '../../lib/payments/payment';
import { read, storefront } from '../../shared/api';
import { isCart, type CartLine } from '../cart/cart-store';

/** The store's last order from this browser. Its token opens the order, so it stays in this browser. */
export interface PlacedOrder {
  number: number;
  token: string;
  total: Money;
  /** `open` until its payment is known to be made or on its way. */
  state: 'open' | 'paid' | 'processing';
  /** What was ordered: taken out of the cart once it is paid, and given back when a slow payment fails. */
  cart?: CartLine[] | undefined;
}

const prefix = 'storefront-order:';
/** What the browser refused to store. */
const unsaved = new Map<string, PlacedOrder>();

/** Kept across reloads, so an order that may be paid already is never paid again as a new one. */
export function readOrder(storeSlug: string): PlacedOrder | null {
  try {
    const order: unknown = JSON.parse(localStorage.getItem(prefix + storeSlug) ?? 'null');
    return unsaved.get(storeSlug) ?? (isOrder(order) ? order : null);
  } catch {
    return unsaved.get(storeSlug) ?? null;
  }
}

export function openOrder(storeSlug: string) {
  const order = readOrder(storeSlug);
  return order?.state === 'open' ? order : null;
}

export function saveOrder(storeSlug: string, order: PlacedOrder) {
  try {
    localStorage.setItem(prefix + storeSlug, JSON.stringify(order));
    unsaved.delete(storeSlug);
  } catch {
    // Storage is off or full: the order is remembered as long as the page.
    unsaved.set(storeSlug, order);
  }
}

/** Tells when another tab changed the order, or may have while this page was away. Answers how to stop. */
export function watchOrder(storeSlug: string, onChange: () => void) {
  const onStorage = ({ key }: StorageEvent) => {
    if (key === null || key === prefix + storeSlug) {
      onChange();
    }
  };
  const onPageShow = ({ persisted }: PageTransitionEvent) => {
    if (persisted) {
      onChange();
    }
  };
  window.addEventListener('storage', onStorage);
  window.addEventListener('pageshow', onPageShow);
  return () => {
    window.removeEventListener('storage', onStorage);
    window.removeEventListener('pageshow', onPageShow);
  };
}

/** Forgets the order, unless another tab has placed a newer one since. */
export function forgetOrder(storeSlug: string, { token }: PlacedOrder) {
  if (readOrder(storeSlug)?.token !== token) {
    return;
  }

  unsaved.delete(storeSlug);
  try {
    localStorage.removeItem(prefix + storeSlug);
  } catch {
    // Nothing was stored.
  }
}

/** Saves what became of an order, unless another tab has a newer one that still waits to be paid. */
export function updateOrder(storeSlug: string, order: PlacedOrder) {
  const waiting = openOrder(storeSlug);
  if (!waiting || waiting.token === order.token) {
    saveOrder(storeSlug, order);
  }
}

/** The key of an order that was sent and not answered yet, by store. It may have been placed all the same. */
const attempts = new Map<string, string>();

export const unansweredAttempt = (storeSlug: string) => attempts.get(storeSlug) ?? null;

export function rememberAttempt(storeSlug: string, key: string) {
  attempts.set(storeSlug, key);
}

export function forgetAttempt(storeSlug: string) {
  attempts.delete(storeSlug);
}

/** What pays an order, by its token. Only in memory: with it anyone could finish the payment or read about it. */
const secrets = new Map<string, string>();

export function rememberSecret({ token }: PlacedOrder, clientSecret: string | null) {
  secrets.set(token, clientSecret ?? '');
}

/** What pays the order: from this page, or asked for again after a reload. */
export async function secretOf(storeSlug: string, { token }: PlacedOrder) {
  const known = secrets.get(token);
  if (known !== undefined) {
    return known;
  }

  const { clientSecret } = read(
    await storefront.POST('/api/storefront/{storeSlug}/orders/payment', {
      params: { path: { storeSlug } },
      body: { token },
    }),
  );
  secrets.set(token, clientSecret ?? '');
  return clientSecret ?? '';
}

/** For an order that may have another payment by now, so that it is asked for again. */
export function forgetSecret({ token }: PlacedOrder) {
  secrets.delete(token);
}

/**
 * Pays an order or asks where its payment is. When the store takes something off an unpaid order, a new payment takes the
 * place of the one this page knows, so a cancelled payment doesn't have to mean that the order is over.
 */
export async function askPayment(
  storeSlug: string,
  order: PlacedOrder,
  ask: (clientSecret: string) => Promise<PaymentResult>,
): Promise<PaymentResult> {
  const secret = await secretOf(storeSlug, order);
  const result = await ask(secret);
  if (result.state !== 'cancelled') {
    return result;
  }

  for (let tries = 1; ; tries++) {
    forgetSecret(order);
    const current = await secretOf(storeSlug, order);
    if (current !== secret && current !== '') {
      return { state: 'open', message: 'The store took something off your order.' };
    }

    if (tries === 4 || !(await isWaiting(order))) {
      return result;
    }

    // The old payment is cancelled a moment before the new one is known.
    await new Promise((resolve) => setTimeout(resolve, 500));
  }
}

async function isWaiting({ token }: PlacedOrder) {
  const { status } = read(
    await storefront.POST('/api/storefront/orders/tracking', { body: { token } }),
  );
  return status === 'awaitingPayment';
}

function isOrder(value: unknown): value is PlacedOrder {
  const order = value as Partial<PlacedOrder> | null;
  return (
    typeof order === 'object' &&
    typeof order?.number === 'number' &&
    typeof order.token === 'string' &&
    typeof order.total?.amount === 'number' &&
    typeof order.total.currency === 'string' &&
    (order.state === 'open' || order.state === 'paid' || order.state === 'processing') &&
    (order.cart === undefined || isCart(order.cart))
  );
}
