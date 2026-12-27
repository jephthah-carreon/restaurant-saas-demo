import { createMemoryHistory } from '@tanstack/react-router';
import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { App } from '../../App';
import { createAppRouter } from '../../router';
import { createQueryClient } from '../../shared/api';

const wait = { timeout: 10_000 };
const usd = (amount: number) => ({ amount, currency: 'USD' });
const store = {
  slug: 'chicago',
  name: 'Harbor Grill Chicago',
  timeZone: 'America/Chicago',
  isOpen: true,
  opensAt: null,
};
const soup = {
  id: 's1',
  name: 'Soup',
  description: null,
  price: usd(600),
  dietaryTags: [],
  image: null,
  isSoldOut: false,
  modifierGroups: [],
};
const line = {
  key: 's1:',
  menuItemId: 's1',
  name: 'Soup',
  optionIds: [],
  quantity: 1,
  price: usd(600),
};
const quote = {
  pricesIncludeTax: false,
  lines: [
    {
      ...soup,
      menuItemId: 's1',
      quantity: 1,
      options: [],
      parts: [],
      unitPrice: usd(600),
      total: usd(600),
      problem: null,
    },
  ],
  subtotal: usd(600),
  deliveryFee: null,
  tip: usd(0),
  taxes: [],
  tax: usd(0),
  total: usd(622),
  problems: [] as string[],
  canBePlaced: true,
  tipPercentages: [],
};
const refused = (status: number, code = 'request.not_found') =>
  Response.json({ status, code, title: 'Refused' }, { status });

interface Order {
  cart: { orderType: string };
  table: string | null;
  pickupAt: string | null;
}

let lookUp: () => Response;
let place: () => Response;
let orderTypes: string[];
let tokens: string[];
let quoted: string[];
let orders: Order[];

beforeEach(() => {
  lookUp = () => Response.json({ storeSlug: 'chicago', name: 'Patio 1' });
  place = () =>
    Response.json({
      number: 7,
      token: 'order-token',
      total: usd(622),
      payment: { provider: 'test', clientSecret: 'secret', publicKey: null },
    });
  orderTypes = ['pickup', 'delivery', 'dineIn'];
  tokens = [];
  quoted = [];
  orders = [];
  localStorage.setItem('storefront-cart:chicago', JSON.stringify([line]));
  window.dispatchEvent(new StorageEvent('storage', { key: null }));
  document.cookie = '__Host-XSRF-TOKEN=token; Secure; Path=/';
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.useRealTimers();
  localStorage.clear();
  sessionStorage.clear();
  window.dispatchEvent(new StorageEvent('storage', { key: null }));
});

const tracked = {
  restaurantName: 'Harbor Grill',
  store,
  number: 7,
  type: 'dineIn',
  tableNumber: 'Patio 1',
  status: 'paid',
  pickupAt: null,
  steps: [],
  lines: [],
  subtotal: usd(600),
  discount: usd(0),
  staffDiscount: usd(0),
  refunded: usd(0),
  taxes: [],
  pricesIncludeTax: false,
  tip: usd(0),
  total: usd(622),
  receipt: { title: 'Receipt', taxIdLabel: null, taxId: null },
};

function open(path = '/table#t=table-token') {
  vi.stubGlobal('fetch', async (request: Request) => {
    const { pathname } = new URL(request.url);
    if (pathname.endsWith('/tables/lookup')) {
      tokens.push(((await request.json()) as { token: string }).token);
      return lookUp();
    }

    if (pathname.endsWith('/quote')) {
      const { orderType } = (await request.json()) as Order['cart'];
      quoted.push(orderType);
      return Response.json(
        orderTypes.includes(orderType)
          ? quote
          : { ...quote, problems: ['orderTypeOff'], canBePlaced: false },
      );
    }

    if (pathname.endsWith('/orders/tracking')) {
      return Response.json(tracked);
    }

    if (pathname.endsWith('/orders')) {
      orders.push((await request.json()) as Order);
      return place();
    }

    if (pathname.endsWith('/test-payments')) {
      return Response.json({ state: 'succeeded' });
    }

    if (pathname.endsWith('/checkout')) {
      return Response.json({
        pickupTimes: ['2027-01-04T18:00:00+00:00'],
        sample: {
          contact: { name: 'Maya Collins', email: 'maya@example.test', phone: '(312) 555-0101' },
          address: { line1: '1', line2: null, city: 'c', region: 'r', postalCode: 'p' },
        },
        instructions: null,
        takesOwnDetails: true,
        payment: { provider: 'test', publicKey: null, wallets: true },
      });
    }

    return Response.json({
      restaurantName: 'Harbor Grill',
      stores: [],
      currency: 'USD',
      pricesIncludeTax: false,
      store,
      orderTypes,
      categories: [{ id: 'c1', name: 'Mains', itemIds: ['s1'] }],
      items: [soup],
      parts: [],
    });
  });
  const queryClient = createQueryClient();
  const history = createMemoryHistory({ initialEntries: [path] });
  const page = render(
    <App queryClient={queryClient} router={createAppRouter(queryClient, history)} />,
  );
  return { ...page, history, refresh: () => act(() => queryClient.refetchQueries()) };
}

const earlier = (storeSlug: string) =>
  JSON.stringify({ storeSlug, name: '9', token: 'earlier', until: Date.now() + 60_000 });
const heading = (name: string) => screen.findByRole('heading', { level: 1, name }, wait);
const atTable = () => screen.findByText('You’re ordering at table Patio 1.', {}, wait);
async function scanAndReachCheckout() {
  open();
  await userEvent.click(await screen.findByRole('link', { name: 'View cart, 1 item' }, wait));
  await userEvent.click(await screen.findByRole('link', { name: 'Go to checkout' }, wait));
  const button = await screen.findByRole('button', { name: 'Pay $6.22' }, wait);
  await waitFor(() => expect(button).not.toHaveAttribute('aria-disabled', 'true'), wait);
  return button;
}

test('a scanned code opens its store’s menu at that table, and its token leaves the address', async () => {
  const seen: string[] = [];
  const observer = new MutationObserver(() => seen.push(document.body.textContent));
  observer.observe(document.body, { childList: true, subtree: true });
  const { history } = open();

  expect(await heading('Harbor Grill Chicago')).toHaveFocus();
  observer.disconnect();
  expect(seen.filter((text) => text.includes('doesn’t work'))).toEqual([]);
  expect(await atTable()).toBeVisible();
  expect(history.location.href).toBe('/chicago');
  expect(history.length).toBe(1);
  expect(tokens).toEqual(['table-token']);
});

test('an order from a table is dine-in there, with nothing else to choose', async () => {
  const button = await scanAndReachCheckout();

  expect(screen.getByText('Dine-in, table Patio 1')).toBeVisible();
  expect(screen.queryByRole('radio', { name: 'Delivery' })).toBeNull();
  expect(screen.queryByLabelText('Pickup time')).toBeNull();
  await userEvent.click(button);

  await heading('Order 7 is placed');
  expect(orders).toHaveLength(1);
  expect(orders[0]).toMatchObject({
    cart: { orderType: 'dineIn' },
    table: 'table-token',
    pickupAt: null,
  });
  expect(new Set(quoted)).toEqual(new Set(['dineIn']));
  expect(screen.getByText('Table')).toBeVisible();
  expect(screen.getByText('Patio 1')).toBeVisible();
});

test('a code replaced while ordering says to scan again, and charges nothing', async () => {
  place = () => refused(409, 'checkout.table_code_invalid');
  await userEvent.click(await scanAndReachCheckout());

  expect(
    await screen.findByText(
      'This table’s code no longer works, and nothing was charged. Scan the code on your table again.',
      {},
      wait,
    ),
  ).toBeVisible();
});

test('a code that was refused at checkout is not offered again', async () => {
  place = () => refused(409, 'checkout.table_code_invalid');
  await userEvent.click(await scanAndReachCheckout());
  await screen.findByText(/no longer works/, {}, wait);
  await userEvent.click(screen.getByRole('link', { name: 'Back to the cart' }));

  await heading('Your cart');
  expect(screen.queryByText(/ordering at table/)).toBeNull();
});

test('a checkout left open past the visit needs a new scan', async () => {
  const button = await scanAndReachCheckout();
  vi.useFakeTimers({ toFake: ['Date'], now: Date.now() + 4 * 60 * 60_000 });
  await userEvent.click(button);

  expect(
    await screen.findByText('Nothing was charged. Scan the code on your table again.', {}, wait),
  ).toBeVisible();
  expect(orders).toEqual([]);
});

test('ordering without a table after a bad code forgets the earlier table', async () => {
  sessionStorage.setItem('storefront-table', earlier('chicago'));
  lookUp = () => refused(404);
  const { history } = open();
  await userEvent.click(await screen.findByRole('link', { name: 'Order without a table' }, wait));
  await waitFor(() => expect(history.location.pathname).toBe('/'));

  expect(sessionStorage.getItem('storefront-table')).toBeNull();
});

test('a table is only for its own store', async () => {
  sessionStorage.setItem('storefront-table', earlier('austin'));
  open('/chicago');

  await heading('Harbor Grill Chicago');
  expect(screen.queryByText(/ordering at table/)).toBeNull();
});

test('a browser that stores nothing keeps the table while the page is open', async () => {
  const off = () => {
    throw new DOMException('Storage is off');
  };
  const spies = [
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(off),
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(off),
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(off),
  ];
  try {
    open();
    await atTable();
    await userEvent.click(screen.getByRole('button', { name: 'I’m not at this table' }));
    expect(screen.queryByText(/ordering at table/)).toBeNull();
  } finally {
    spies.forEach((spy) => spy.mockRestore());
  }
});

test.each(['/table', '/table#t=', '/table#t=wrong'])('%s is no table', async (path) => {
  lookUp = () => refused(404);
  open(path);

  expect(await heading('This table code doesn’t work')).toBeVisible();
  expect(screen.getByRole('link', { name: 'Order without a table' })).toHaveAttribute('href', '/');
});

test('a code that could not be looked up is tried again', async () => {
  lookUp = () => refused(429);
  open();
  const again = await screen.findByRole('button', { name: 'Try again' }, wait);
  lookUp = () => Response.json({ storeSlug: 'chicago', name: 'Patio 1' });
  await userEvent.click(again);

  expect(await atTable()).toBeVisible();
});

test('someone who isn’t at the table orders for pickup or delivery', async () => {
  open();
  await atTable();
  await userEvent.click(screen.getByRole('button', { name: 'I’m not at this table' }));

  expect(screen.queryByText(/ordering at table/)).toBeNull();
  expect(await heading('Harbor Grill Chicago')).toHaveFocus();
  await userEvent.click(screen.getByRole('link', { name: 'View cart, 1 item' }));
  await userEvent.click(await screen.findByRole('link', { name: 'Go to checkout' }, wait));
  expect(await screen.findByLabelText('Pickup time', {}, wait)).toBeVisible();
  expect(quoted).not.toContain('dineIn');
});

test('the table is remembered over a reload, for this visit only', async () => {
  const first = open();
  await atTable();
  first.unmount();
  const again = open('/chicago');
  await atTable();
  again.unmount();

  vi.useFakeTimers({ toFake: ['Date'], now: Date.now() + 4 * 60 * 60_000 });
  open('/chicago');
  await heading('Harbor Grill Chicago');
  expect(screen.queryByText(/ordering at table/)).toBeNull();
});

test('a store that takes no orders at its tables says so', async () => {
  orderTypes = ['pickup'];
  open();

  expect(
    await screen.findByText('This store isn’t taking orders at its tables right now.', {}, wait),
  ).toBeVisible();
  expect(screen.queryByRole('link', { name: 'View cart, 1 item' })).toBeNull();
  await userEvent.click(screen.getByRole('button', { name: 'I’m not at this table' }));
  expect(screen.getByRole('link', { name: 'View cart, 1 item' })).toBeVisible();
});
