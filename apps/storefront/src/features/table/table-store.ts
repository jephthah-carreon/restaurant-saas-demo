import { useSyncExternalStore } from 'react';

/** The table whose code the customer scanned. The server checks its token again with the order. */
export interface Table {
  storeSlug: string;
  name: string;
  token: string;
}

const key = 'storefront-table';
/** A tab can stay open for days, and an order from home must not go to a table. */
const visit = 4 * 60 * 60_000;
const listeners = new Set<() => void>();
/** What the browser refused to store. */
let unsaved: string | null = null;
let last: { text: string | null; table: (Table & { until: number }) | null } = {
  text: null,
  table: null,
};

/** The table this tab orders for at the store, or null. */
export function useTable(storeSlug: string) {
  return useSyncExternalStore(subscribe, () => readTable(storeSlug));
}

export function readTable(storeSlug: string): Table | null {
  const text = stored();
  if (text !== last.text) {
    last = { text, table: parsed(text) };
  }

  const { table } = last;
  return table?.storeSlug === storeSlug && Date.now() < table.until ? table : null;
}

/** Only for this tab, unlike the cart: the table belongs to this visit. */
export function saveTable(table: Table) {
  const text = JSON.stringify({ ...table, until: Date.now() + visit });
  try {
    sessionStorage.setItem(key, text);
    unsaved = null;
  } catch {
    // Storage is off or full: the table is remembered as long as the page.
    unsaved = text;
  }

  notify();
}

export function forgetTable() {
  unsaved = null;
  try {
    sessionStorage.removeItem(key);
  } catch {
    // Nothing was stored.
  }

  notify();
}

function stored() {
  try {
    return unsaved ?? sessionStorage.getItem(key);
  } catch {
    return unsaved;
  }
}

function parsed(text: string | null) {
  try {
    const table = JSON.parse(text ?? 'null') as (Table & { until: number }) | null;
    return typeof table?.storeSlug === 'string' &&
      typeof table.name === 'string' &&
      typeof table.token === 'string' &&
      typeof table.until === 'number'
      ? table
      : null;
  } catch {
    return null;
  }
}

function notify() {
  for (const listener of listeners) {
    listener();
  }
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}
