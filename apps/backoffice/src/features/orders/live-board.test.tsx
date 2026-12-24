import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { onlineManager } from '@tanstack/react-query';
import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import type { OrderChange } from '../../lib/realtime/live-updates';
import { austin, open, owner, problem, serve } from '../../test/serve';

type Kitchen = BackofficeSchemas['KitchenResponse'];
type KitchenOrder = BackofficeSchemas['KitchenOrderResponse'];

interface Live {
  change: (change: unknown) => void;
  setLive: (live: boolean) => void;
  watching: string[];
}

const live = vi.hoisted((): Live => ({ change: () => {}, setLive: () => {}, watching: [] }));

vi.mock('../../lib/realtime/live-updates', () => ({
  watchOrders: (
    storeId: string,
    handlers: { onChange: (change: OrderChange) => void; onLive: (live: boolean) => void },
  ) => {
    live.watching.push(storeId);
    live.change = handlers.onChange as (change: unknown) => void;
    live.setLive = handlers.onLive;
    return () => live.watching.splice(live.watching.indexOf(storeId), 1);
  },
}));

const chime = vi.hoisted(() => vi.fn());
vi.mock('./chime', () => ({ chime }));

const kitchenPath = `GET /api/backoffice/stores/${austin.id}/orders/kitchen`;
const me = {
  ...owner,
  permissions: ['orders.read', 'orders.manage'],
  stores: { allStores: true, storeIds: [], open: [austin] },
};
const minutesAgo = (minutes: number) => new Date(Date.now() - minutes * 60_000).toISOString();

const order = (number: number, change: Partial<KitchenOrder> = {}): KitchenOrder => ({
  id: `order-${number}`,
  number,
  source: 'web',
  type: 'pickup',
  status: 'paid',
  placedAt: minutesAgo(13),
  paidAt: minutesAgo(12),
  statusSince: minutesAgo(12),
  pickupAt: null,
  customerName: 'Sam Diaz',
  tableNumber: null,
  instructions: null,
  lines: [
    {
      id: `line-${number}`,
      kind: 'item',
      parentLineId: null,
      name: 'Classic burger',
      quantity: 2,
      options: ['No onion'],
    },
  ],
  nextStatuses: ['preparing'],
  etag: `"${number}"`,
  ...change,
});

const kitchen = (orders: KitchenOrder[], change: Partial<Kitchen> = {}): Kitchen => ({
  storeId: austin.id,
  storeName: austin.name,
  canChange: true,
  readOnlyReason: null,
  orders,
  hasMore: false,
  ...change,
});

function board(replies: Kitchen[], routes: Parameters<typeof serve>[0] = {}) {
  const sent = serve({
    'GET /api/backoffice/me': Response.json(me),
    [kitchenPath]: replies.map((reply) => Response.json(reply)),
    ...routes,
  });
  open('/manage/orders');
  return sent;
}

const column = async (name: string) => within(await screen.findByRole('region', { name }));
const reads = (sent: { path: string }[]) =>
  sent.filter(({ path }) => path.endsWith('/kitchen')).length;

beforeEach(() => {
  localStorage.clear();
  live.watching = [];
  chime.mockClear();
});

afterEach(() => {
  vi.useRealTimers();
  onlineManager.setOnline(true);
});

test('orders stand in the column of their status with what to make and how long they wait', async () => {
  board([
    kitchen([
      order(12, { instructions: 'Ring twice' }),
      order(9, { status: 'preparing', type: 'delivery', nextStatuses: ['ready'] }),
      order(7, { status: 'ready', type: 'dineIn', tableNumber: '4', nextStatuses: ['completed'] }),
      order(5, { status: 'outForDelivery', type: 'delivery', nextStatuses: ['delivered'] }),
    ]),
  ]);

  const waiting = await column('New');
  const card = within(waiting.getByRole('article', { name: 'Order 12' }));
  expect(card.getByText('Sam Diaz')).toBeInTheDocument();
  expect(card.getByText('Waiting 12 min')).toBeInTheDocument();
  expect(card.getByText('2 × Classic burger')).toBeInTheDocument();
  expect(card.getByText('No onion')).toBeInTheDocument();
  expect(card.getByText('Ring twice')).toBeInTheDocument();
  expect((await column('Preparing')).getByRole('article', { name: 'Order 9' })).toBeVisible();
  expect((await column('Ready')).getByText('Table 4')).toBeInTheDocument();
  expect(
    (await column('Out for delivery')).getByRole('button', { name: 'Mark order 5 delivered' }),
  ).toBeVisible();
  expect(live.watching).toEqual([austin.id]);
});

test('a new order appears without a refresh, marked new, and sounds only when asked to', async () => {
  board([
    kitchen([order(12)]),
    kitchen([order(12), order(13)]),
    kitchen([order(12), order(13), order(14)]),
  ]);
  const waiting = await column('New');
  act(() => live.setLive(true));
  await waitFor(() => waiting.getByRole('article', { name: 'Order 13' }));

  const arrived = within(waiting.getByRole('article', { name: 'Order 13' }));
  expect(arrived.getByText('New')).toBeInTheDocument();
  expect(
    within(waiting.getByRole('article', { name: 'Order 12' })).queryByText('New'),
  ).not.toBeInTheDocument();
  expect(screen.getByText('Order 13 came in.')).toBeInTheDocument();
  expect(chime).not.toHaveBeenCalled();

  await userEvent.click(screen.getByRole('button', { name: 'Sound for new orders' }));
  expect(chime).toHaveBeenCalledTimes(1);
  act(() => live.change({ orderId: 'order-14', status: 'paid', etag: '"14"' }));
  await waitFor(() => waiting.getByRole('article', { name: 'Order 14' }));
  expect(chime).toHaveBeenCalledTimes(2);
});

test('a change the board shows already is not read again', async () => {
  const sent = board([kitchen([order(12)])]);
  await column('New');
  const before = reads(sent);

  act(() => live.change({ orderId: 'order-12', status: 'paid', etag: '"12"' }));
  act(() => live.change({ orderId: 'other', status: 'awaitingPayment', etag: '"1"' }));
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)));
  expect(reads(sent)).toBe(before);

  act(() => live.change({ orderId: 'order-12', status: 'cancelled', etag: '"13"' }));
  await waitFor(() => expect(reads(sent)).toBe(before + 1));
});

test('everything is read again when the connection is back and every 30 seconds', async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  const sent = board([kitchen([order(12)])]);
  await column('New');
  expect(screen.getByText(/Not live/)).toBeInTheDocument();
  const before = reads(sent);

  act(() => live.setLive(true));
  await waitFor(() => expect(reads(sent)).toBe(before + 1));
  expect(screen.getByText('Live')).toBeInTheDocument();
  await act(() => vi.advanceTimersByTimeAsync(30_000));
  expect(reads(sent)).toBe(before + 2);
  act(() => live.setLive(false));
  expect(screen.getByText(/Not live/)).toBeInTheDocument();
});

test('an order is moved along by keyboard, and the focus goes with it', async () => {
  const sent = board(
    [
      kitchen([order(12), order(13)]),
      kitchen([order(13), order(12, { status: 'preparing', nextStatuses: ['ready'] })]),
    ],
    {
      [`POST /api/backoffice/stores/${austin.id}/orders/order-12/status`]: Response.json({
        history: [{ to: 'preparing', actorName: owner.displayName }],
      }),
    },
  );
  const start = (await column('New')).getByRole('button', { name: 'Start order 12' });
  start.focus();
  await userEvent.keyboard('{Enter}');

  const preparing = await column('Preparing');
  await waitFor(() => expect(preparing.getByRole('article', { name: 'Order 12' })).toHaveFocus());
  expect(sent.find(({ method }) => method === 'POST')?.body).toEqual({
    status: 'preparing',
    expectedStatus: 'paid',
  });
  expect(screen.getByText('Order 12 is being prepared.')).toBeInTheDocument();
});

test('when someone else was first, it says who moved the order and shows where it is', async () => {
  board(
    [kitchen([order(12)]), kitchen([order(12, { status: 'ready', nextStatuses: ['completed'] })])],
    {
      [`POST /api/backoffice/stores/${austin.id}/orders/order-12/status`]: problem(
        409,
        'order.moved',
        {
          detail: 'Someone moved this order before you.',
          order: { status: 'ready', since: minutesAgo(0), actorName: 'Alex Kim', etag: '"13"' },
        },
      ),
    },
  );
  await userEvent.click((await column('New')).getByRole('button', { name: 'Start order 12' }));

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Order 12 was already moved by Alex Kim. It is now ready.',
  );
  const ready = await column('Ready');
  await waitFor(() => expect(ready.getByRole('article', { name: 'Order 12' })).toHaveFocus());
});

const step = (to: string, actorName: string | null) => ({
  to,
  at: minutesAgo(0),
  actorType: 'staffMember',
  actorName,
});
const statusPath = `POST /api/backoffice/stores/${austin.id}/orders/order-12/status`;
const started = [
  kitchen([order(12)]),
  kitchen([order(12, { status: 'preparing', nextStatuses: ['ready'] })]),
];

test('when someone else had just made the same move, it says so and not that you did', async () => {
  board(started, {
    [statusPath]: Response.json({
      status: 'preparing',
      history: [step('paid', null), step('preparing', 'Alex Kim')],
    }),
  });
  await userEvent.click((await column('New')).getByRole('button', { name: 'Start order 12' }));

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Order 12 was already moved by Alex Kim. It is now being prepared.',
  );
  expect(screen.queryByText('Order 12 is being prepared.')).not.toBeInTheDocument();
});

test('a support session that moves an order is told it did', async () => {
  board(started, {
    'GET /api/backoffice/me': Response.json({
      ...me,
      support: { endsAt: minutesAgo(-30), readOnly: false },
    }),
    [statusPath]: Response.json({
      status: 'preparing',
      history: [step('preparing', 'Platform Support')],
    }),
  });
  await userEvent.click((await column('New')).getByRole('button', { name: 'Start order 12' }));

  expect(await screen.findByText('Order 12 is being prepared.')).toBeInTheDocument();
});

test('a card someone else moves takes the focus it had along', async () => {
  board(started);
  (await column('New')).getByRole('button', { name: 'Details of order 12' }).focus();

  act(() => live.setLive(true));

  const preparing = await column('Preparing');
  await waitFor(() => expect(preparing.getByRole('article', { name: 'Order 12' })).toHaveFocus());
});

test('without a network the board says from when its orders are', async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  board([], {
    [kitchenPath]: [Response.json(kitchen([order(12)])), () => Promise.reject(new TypeError())],
  });
  await column('New');

  onlineManager.setOnline(false);
  await act(() => vi.advanceTimersByTimeAsync(40_000));

  expect(screen.getByText(/These orders are from/)).toBeInTheDocument();
});

test('the wait follows the server when the clock of the device is wrong', async () => {
  const serverNow = Date.now() - 5 * 60_000;
  board([], {
    [kitchenPath]: Response.json(
      kitchen([order(12, { paidAt: new Date(serverNow - 2.5 * 60_000).toISOString() })]),
      { headers: { Date: new Date(serverNow).toUTCString() } },
    ),
  });

  expect((await column('New')).getByText('Waiting 2 min')).toBeInTheDocument();
});

test('a pickup time names its time zone', async () => {
  board([kitchen([order(12, { pickupAt: new Date().toISOString() })])]);
  const zone = new Intl.DateTimeFormat(undefined, { timeZoneName: 'short', hour: 'numeric' })
    .formatToParts(new Date())
    .find(({ type }) => type === 'timeZoneName')?.value;

  expect((await column('New')).getByText(/^For /)).toHaveTextContent(zone ?? 'no zone');
});

test('coming back to the page marks nothing that was paid meanwhile', async () => {
  board([kitchen([order(12)]), kitchen([order(12), order(13)])]);
  await column('New');
  const navigation = within(screen.getByRole('navigation', { name: 'Back office' }));
  await userEvent.click(navigation.getByRole('link', { name: 'Home' }));
  await waitFor(() => expect(screen.queryByRole('region', { name: 'New' })).toBeNull());
  await userEvent.click(navigation.getByRole('link', { name: 'Orders' }));

  const waiting = await column('New');
  const card = await waiting.findByRole('article', { name: 'Order 13' });
  expect(within(card).queryByText('New')).not.toBeInTheDocument();
  expect(screen.queryByText('Order 13 came in.')).not.toBeInTheDocument();
});

test('without the right to change orders the board only shows them, and says why', async () => {
  board([
    kitchen([order(12)], {
      canChange: false,
      readOnlyReason: 'This support session can only look.',
    }),
  ]);
  const waiting = await column('New');

  expect(screen.getByText('This support session can only look.')).toBeInTheDocument();
  expect(waiting.queryByRole('button', { name: 'Start order 12' })).not.toBeInTheDocument();
  expect(waiting.getByRole('button', { name: 'Details of order 12' })).toBeVisible();
});

test('the details show the customer, the amounts and who moved the order', async () => {
  const usd = (amount: number) => ({ amount, currency: 'USD' });
  const details: BackofficeSchemas['OrderResponse'] = {
    id: 'order-12',
    storeId: austin.id,
    storeName: austin.name,
    number: 12,
    businessDate: '2026-12-24',
    placedAt: minutesAgo(13),
    source: 'web',
    type: 'delivery',
    status: 'paid',
    paymentStatus: 'paid',
    pickupAt: null,
    tableNumber: null,
    customer: { name: 'Sam Diaz', email: 'sam@example.test', phone: '555 0100' },
    address: { line1: '1 Main St', line2: null, city: 'Austin', region: 'TX', postalCode: '78701' },
    instructions: 'Ring twice',
    detailsErased: false,
    lines: [
      {
        id: 'l1',
        kind: 'item',
        parentLineId: null,
        name: 'Classic burger',
        quantity: 2,
        options: ['No onion'],
        unitPrice: usd(1000),
        total: usd(2000),
        discount: usd(0),
      },
    ],
    discounts: [{ kind: 'promoCode', code: 'SPRING', reason: null, amount: usd(200) }],
    taxes: [{ name: 'Sales tax', rate: 0.0825, amount: usd(165) }],
    pricesIncludeTax: false,
    subtotal: usd(2000),
    charges: usd(0),
    discount: usd(200),
    tax: usd(165),
    tip: usd(300),
    total: usd(2465),
    refunded: usd(0),
    payments: [
      {
        state: 'succeeded',
        amount: usd(2465),
        method: 'card',
        cardBrand: 'visa',
        cardLast4: '4242',
        paidAt: minutesAgo(12),
      },
    ],
    history: [
      { to: 'awaitingPayment', at: minutesAgo(13), actorType: 'customer', actorName: null },
      { to: 'paid', at: minutesAgo(12), actorType: 'system', actorName: null },
      { to: 'preparing', at: minutesAgo(5), actorType: 'staffMember', actorName: 'Alex Kim' },
    ],
    nextStatuses: ['preparing'],
    canChange: true,
    readOnlyReason: null,
    etag: '"12"',
  };
  board([kitchen([order(12)])], {
    [`GET /api/backoffice/stores/${austin.id}/orders/order-12`]: Response.json(details),
  });
  const opener = (await column('New')).getByRole('button', { name: 'Details of order 12' });
  await userEvent.click(opener);

  const dialog = within(await screen.findByRole('dialog', { name: 'Order 12' }));
  expect(await dialog.findByText('555 0100')).toBeInTheDocument();
  expect(dialog.getByText('1 Main St, Austin, TX, 78701')).toBeInTheDocument();
  expect(dialog.getByText('$24.65')).toBeInTheDocument();
  expect(dialog.getByText('Discount (SPRING)').nextSibling).toHaveTextContent('−$2.00');
  expect(dialog.getByText(/by Alex Kim/)).toBeInTheDocument();
  await userEvent.click(dialog.getByRole('button', { name: 'Close' }));
  await waitFor(() => expect(opener).toHaveFocus());
});

test('open details follow the order, and closing them never loses the focus', async () => {
  const detailsPath = `GET /api/backoffice/stores/${austin.id}/orders/order-12`;
  const sent = board(started, { [detailsPath]: problem(503, 'error') });
  await userEvent.click((await column('New')).getByRole('button', { name: 'Details of order 12' }));
  const dialog = await screen.findByRole('dialog', { name: 'Order 12' });
  const detailReads = () => sent.filter(({ path }) => path.endsWith('/order-12')).length;
  await waitFor(() => expect(detailReads()).toBeGreaterThan(0));

  act(() => live.change({ orderId: 'order-12', status: 'preparing', etag: '"13"' }));
  await waitFor(() => expect(reads(sent)).toBe(2));
  await userEvent.click(within(dialog).getByRole('button', { name: 'Close' }));

  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  await waitFor(() => expect(document.body).not.toHaveFocus());
});

test('when reading fails, the board says from when its orders are', async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  board([], { [kitchenPath]: [Response.json(kitchen([order(12)])), problem(503, 'error')] });
  await column('New');

  act(() => live.setLive(true));
  await act(() => vi.advanceTimersByTimeAsync(3_000));

  expect(await screen.findByText(/These orders are from/)).toBeInTheDocument();
  expect((await column('New')).getByRole('article', { name: 'Order 12' })).toBeVisible();
});

test('a store that is no longer yours takes the board away', async () => {
  board([], {
    [kitchenPath]: [Response.json(kitchen([order(12)])), problem(404, 'request.not_found')],
  });
  await column('New');

  act(() => live.setLive(true));

  expect(await screen.findByText('This store is no longer one of yours.')).toBeInTheDocument();
  expect(screen.queryByRole('article')).not.toBeInTheDocument();
});

test('the navigation shows orders to those who may see them', async () => {
  serve({
    'GET /api/backoffice/me': Response.json({ ...me, permissions: [] }),
  });
  open('/manage/orders');

  expect(await screen.findByRole('navigation', { name: 'Back office' })).toBeVisible();
  expect(screen.queryByRole('link', { name: 'Orders' })).not.toBeInTheDocument();
  expect(screen.queryByRole('region', { name: 'New' })).not.toBeInTheDocument();
});
