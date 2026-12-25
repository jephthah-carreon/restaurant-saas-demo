import type { StorefrontSchemas } from '@demo/api-client/storefront';
import { useSyncExternalStore } from 'react';
import type { Choices } from '../item/selection';

type Money = StorefrontSchemas['Money'];

/** A dish with its choices. `price` is what one cost when it was added, only to point out that it changed. */
export interface CartItem extends Choices {
  menuItemId: string;
  name: string;
  price: Money;
}

export interface CartLine extends CartItem {
  /** The dish and its choices, so a cart has each combination once. */
  key: string;
  quantity: number;
}

/** The API refuses more. */
export const maxLines = 20;
export const maxQuantity = 50;

/** What to tell a customer whose cart is at a limit. */
export const limitText: Record<CartLimit, string> = {
  lines: `Your cart is full. An order can have up to ${maxLines} different dishes.`,
  quantity: `An order can have up to ${maxQuantity} of a dish.`,
};

const prefix = 'storefront-cart:';
const none: CartLine[] = [];
/** Each store's cart as last read or written, so a page keeps its cart when the browser stores nothing. */
const carts = new Map<string, CartLine[]>();
const listeners = new Set<() => void>();

/** The store's cart. The browser keeps one per address, so each restaurant has its own. */
export function useCart(storeSlug: string) {
  return useSyncExternalStore(subscribe, () => read(storeSlug));
}

/** Which limit a cart is at: its different dishes, or how many of one. */
export type CartLimit = 'lines' | 'quantity';

/** Adds one, or answers the limit that stops it. */
export function addToCart(storeSlug: string, item: CartItem): CartLimit | null {
  return add(storeSlug, read(storeSlug), item);
}

/** Puts an item in the place of one of another, or answers the limit that stops it. */
export function swapOne(storeSlug: string, from: CartItem, to: CartItem): CartLimit | null {
  const { key } = lineOf(from, 1);
  const rest = read(storeSlug)
    .map((line) => (line.key === key ? { ...line, quantity: line.quantity - 1 } : line))
    .filter(({ quantity }) => quantity > 0);
  return add(storeSlug, rest, to);
}

function add(storeSlug: string, lines: CartLine[], item: CartItem): CartLimit | null {
  const line = lineOf(item, 1);
  const same = lines.find(({ key }) => key === line.key);
  if (same ? same.quantity >= maxQuantity : lines.length >= maxLines) {
    return same ? 'quantity' : 'lines';
  }

  write(storeSlug, joined([...lines, line]));
  return null;
}

export function setQuantity(storeSlug: string, key: string, quantity: number) {
  write(
    storeSlug,
    read(storeSlug).map((line) =>
      line.key === key ? { ...line, quantity: within(quantity) } : line,
    ),
  );
}

/** Gives a line other choices; it joins the line that already has them. Answers the limit that stops it. */
export function changeLine(storeSlug: string, key: string, item: CartItem): CartLimit | null {
  const lines = joined(
    read(storeSlug).map((line) => (line.key === key ? lineOf(item, line.quantity) : line)),
  );
  if (lines.some(({ quantity }) => quantity > maxQuantity)) {
    return 'quantity';
  }

  write(storeSlug, lines);
  return null;
}

export function removeLine(storeSlug: string, key: string) {
  write(
    storeSlug,
    read(storeSlug).filter((line) => line.key !== key),
  );
}

/** Takes what was ordered out of the cart, so that what was added since stays. */
export function takeOrdered(storeSlug: string, ordered: CartLine[]) {
  const quantities = new Map(ordered.map(({ key, quantity }) => [key, quantity]));
  write(
    storeSlug,
    read(storeSlug)
      .map((line) => ({ ...line, quantity: line.quantity - (quantities.get(line.key) ?? 0) }))
      .filter(({ quantity }) => quantity > 0),
  );
}

/** Gives back what an order that wasn't paid after all took out of the cart, as far as a cart can hold it. */
export function restoreCart(storeSlug: string, ordered: CartLine[]) {
  write(
    storeSlug,
    joined([...ordered, ...read(storeSlug)])
      .slice(0, maxLines)
      .map((line) => ({ ...line, quantity: within(line.quantity) })),
  );
}

export const isCart = (value: unknown): value is CartLine[] =>
  Array.isArray(value) && value.length <= maxLines && value.every(isLine);

const within = (quantity: number) => Math.min(Math.max(quantity, 1), maxQuantity);

function lineOf(item: CartItem, quantity: number): CartLine {
  const optionIds = item.optionIds.toSorted();
  const parts = item.parts
    ?.map((part) => ({ ...part, optionIds: part.optionIds.toSorted() }))
    .toSorted((one, other) => one.optionId.localeCompare(other.optionId));
  const made = parts?.map((part) => `|${part.optionId}:${part.optionIds.join()}`).join('') ?? '';
  return {
    ...item,
    optionIds,
    ...(parts ? { parts } : {}),
    quantity,
    key: `${item.menuItemId}:${optionIds.join()}${made}`,
  };
}

/** One line for each key, in the first one's place, at the last one's price. */
function joined(lines: CartLine[]) {
  const byKey = new Map<string, CartLine>();
  for (const line of lines) {
    const same = byKey.get(line.key);
    byKey.set(line.key, same ? { ...line, quantity: same.quantity + line.quantity } : line);
  }

  return [...byKey.values()];
}

function read(storeSlug: string) {
  let lines = carts.get(storeSlug);
  if (lines === undefined) {
    lines = stored(storeSlug);
    carts.set(storeSlug, lines);
  }

  return lines;
}

function stored(storeSlug: string) {
  try {
    const lines: unknown = JSON.parse(localStorage.getItem(prefix + storeSlug) ?? '[]');
    return Array.isArray(lines) ? lines.filter(isLine).slice(0, maxLines) : none;
  } catch {
    return none;
  }
}

function isLine(value: unknown): value is CartLine {
  const line = value as Partial<CartLine> | null;
  return (
    typeof line === 'object' &&
    typeof line?.key === 'string' &&
    typeof line.menuItemId === 'string' &&
    typeof line.name === 'string' &&
    Number.isInteger(line.quantity) &&
    line.quantity === within(line.quantity!) &&
    typeof line.price?.amount === 'number' &&
    typeof line.price.currency === 'string' &&
    isIds(line.optionIds) &&
    // Only a combo has parts, and a cart kept from before combos has none.
    (line.parts === undefined ||
      (Array.isArray(line.parts) &&
        line.parts.every((part) => typeof part?.optionId === 'string' && isIds(part.optionIds))))
  );
}

const isIds = (value: unknown) =>
  Array.isArray(value) && value.every((id) => typeof id === 'string');

function write(storeSlug: string, lines: CartLine[]) {
  carts.set(storeSlug, lines);
  try {
    localStorage.setItem(prefix + storeSlug, JSON.stringify(lines));
  } catch {
    // Storage is off or full: the cart lasts as long as the page.
  }

  notify();
}

function notify() {
  for (const listener of listeners) {
    listener();
  }
}

// Another tab changed a cart, or cleared them all.
window.addEventListener('storage', ({ key }) => {
  if (key === null) {
    carts.clear();
  } else if (key.startsWith(prefix)) {
    carts.delete(key.slice(prefix.length));
  }

  notify();
});

// A page brought back by Back or Forward missed what other tabs did.
window.addEventListener('pageshow', ({ persisted }) => {
  if (persisted) {
    carts.clear();
    notify();
  }
});

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}
