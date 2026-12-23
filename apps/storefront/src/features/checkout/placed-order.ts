import type { Money } from '@demo/ui/money';
import { isCart, type CartLine } from '../cart/cart-store';

/** The store's last order from this browser. Its token opens the order, so it stays in this browser. */
export interface PlacedOrder {
  number: number;
  token: string;
  clientSecret: string;
  total: Money;
  /** `open` until its payment is known to be made or on its way. */
  state: 'open' | 'paid' | 'processing';
  /** What was in the cart, to give back when a slow payment fails. */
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

function isOrder(value: unknown): value is PlacedOrder {
  const order = value as Partial<PlacedOrder> | null;
  return (
    typeof order === 'object' &&
    typeof order?.number === 'number' &&
    typeof order.token === 'string' &&
    typeof order.clientSecret === 'string' &&
    typeof order.total?.amount === 'number' &&
    typeof order.total.currency === 'string' &&
    (order.state === 'open' || order.state === 'paid' || order.state === 'processing') &&
    (order.cart === undefined || isCart(order.cart))
  );
}
