import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { onlineManager } from '@tanstack/react-query';
import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import type { OrderChange } from '../../lib/realtime/live-updates';
import { details, mealLines, minutesAgo, page, summary, usd } from '../../test/orders';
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
const listPath = `GET /api/backoffice/stores/${austin.id}/orders/unpaid`;
const me = {
  ...owner,
  permissions: ['orders.read', 'orders.manage'],
  stores: { allStores: true, storeIds: [], open: [austin] },
};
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
      givenBack: 0,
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
  failedRefunds: 0,
  ...change,
});

function board(replies: Kitchen[], routes: Parameters<typeof serve>[0] = {}) {
  const sent = serve({
    'GET /api/backoffice/me': Response.json(me),
    [kitchenPath]: replies.map((reply) => Response.json(reply)),
    [listPath]: Response.json(page([])),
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
  expect(screen.getByText(/^Connecting/)).toBeInTheDocument();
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

test.each([
  [1, 'A refund failed, so its customer still has to get the money.'],
  [2, 'Refunds of 2 orders failed, so their customers still have to get the money.'],
])('%i failed refunds are brought up on the board', async (failedRefunds, text) => {
  board([{ ...kitchen([]), failedRefunds, hasMore: true }]);

  expect(await screen.findByText(new RegExp(text), undefined, { timeout: 20_000 })).toBeVisible();
  expect(screen.getByText(/The ones that wait longest and the newest are shown/)).toBeVisible();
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

test.each([
  ['on time', { placedAt: minutesAgo(31), paidAt: minutesAgo(2) }, false],
  ['long after it was placed', { placedAt: minutesAgo(200), paidAt: minutesAgo(2) }, true],
  [
    'after its pickup time',
    { placedAt: minutesAgo(12), pickupAt: minutesAgo(5), paidAt: minutesAgo(2) },
    true,
  ],
])('an order paid %s says so when that is late', async (_, times, late) => {
  board([kitchen([order(12, times)])]);

  const card = await (await column('New')).findByRole('article', { name: 'Order 12' });
  expect(within(card).queryAllByText(/^Paid late: placed at/)).toHaveLength(late ? 1 : 0);
});

test('coming back to the page marks nothing that was paid meanwhile', async () => {
  board([kitchen([order(12)]), kitchen([order(12), order(13)])]);
  await column('New');
  const navigation = within(screen.getByRole('navigation', { name: 'Back office' }));
  await userEvent.click(navigation.getByRole('link', { name: 'Home' }));
  // A slow page covers the board before the board is gone, so its absence isn't enough.
  await screen.findByText(/^Welcome, Olive Owner/, undefined, { timeout: 20_000 });
  expect(screen.queryByRole('region', { name: 'New' })).not.toBeInTheDocument();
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

test('a dish the customer got money back for says so', async () => {
  const [dish] = order(12).lines;
  board([kitchen([order(12, { lines: [{ ...dish!, givenBack: 1 }] }), order(13)])]);

  const waiting = await column('New');
  expect(waiting.getAllByText(/refunded/)).toHaveLength(1);
  expect(
    within(waiting.getByRole('article', { name: 'Order 12' })).getByText('1 refunded'),
  ).toBeVisible();
});

test('a part of a combo says which combo it is in, on the card and in the details', async () => {
  const lines = mealLines.map((line) => ({ ...line, givenBack: 0 }));
  board([kitchen([order(12, { lines })])], {
    [`GET /api/backoffice/stores/${austin.id}/orders/order-12`]: Response.json({
      ...details,
      lines: mealLines,
    }),
  });
  const waiting = await column('New');
  const card = within(waiting.getByRole('article', { name: 'Order 12' }));
  expect(card.getAllByRole('listitem').map(({ textContent }) => textContent)).toEqual([
    '2 × Burger meal',
    '2 × Burger, part of Burger mealNo pickles',
    '2 × Cola, part of Burger meal',
  ]);

  await userEvent.click(waiting.getByRole('button', { name: 'Details of order 12' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Order 12' }));
  expect(await dialog.findByText('2 × Cola')).toHaveTextContent('2 × Cola, part of Burger meal');
});

test('the details show the customer, the amounts and who moved the order', async () => {
  board([kitchen([order(12)])], {
    [`GET /api/backoffice/stores/${austin.id}/orders/order-12`]: Response.json(details),
  });
  const opener = (await column('New')).getByRole('button', { name: 'Details of order 12' });
  await userEvent.click(opener);

  const dialog = within(await screen.findByRole('dialog', { name: 'Order 12' }));
  expect(await dialog.findByText('555 0100')).toBeInTheDocument();
  expect(dialog.getByText('1 Main St, Austin, TX, 78701')).toBeInTheDocument();
  expect(dialog.getAllByText('$24.65')).toHaveLength(2);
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

const unpaid = {
  ...details,
  status: 'awaitingPayment' as const,
  paymentStatus: 'unpaid' as const,
  payments: [],
  discounts: [],
  discount: usd(0),
  history: details.history.slice(0, 1),
  canDiscount: true,
};
const detailsPath = `GET /api/backoffice/stores/${austin.id}/orders/order-12`;
const discountPath = `POST /api/backoffice/stores/${austin.id}/orders/order-12/discounts`;

async function openUnpaid() {
  const waiting = await column('Waiting for payment');
  await userEvent.click(waiting.getByRole('button', { name: 'Details of order 12' }));
  return within(await screen.findByRole('dialog', { name: 'Order 12' }));
}

test('orders that wait for their payment are listed under the board as they come', async () => {
  board([kitchen([])], {
    [listPath]: [
      Response.json(page([summary(12, '"12"')])),
      Response.json(page([summary(12, '"12"'), summary(13, '"13"')])),
      Response.json(page([])),
    ],
  });

  const waiting = await column('Waiting for payment');
  expect(waiting.getByText('$24.65')).toBeInTheDocument();
  act(() => live.change({ orderId: 'order-13', status: 'awaitingPayment', etag: '"13"' }));
  expect(await waiting.findByRole('button', { name: 'Details of order 13' })).toBeVisible();
  act(() => live.change({ orderId: 'order-12', status: 'paid', etag: '"14"' }));
  await waitFor(() =>
    expect(screen.queryByRole('region', { name: 'Waiting for payment' })).not.toBeInTheDocument(),
  );
});

test('staff take a percent off an unpaid order and say why', async () => {
  const cheaper = {
    ...unpaid,
    discounts: [{ kind: 'comp' as const, code: null, reason: 'Waited too long', amount: usd(200) }],
    total: usd(2248),
    etag: '"13"',
  };
  const headers: (string | null)[] = [];
  const sent = board([kitchen([])], {
    [listPath]: [
      Response.json(page([summary(12, '"12"')])),
      Response.json(page([summary(12, '"13"', 2248)])),
    ],
    [detailsPath]: [Response.json(unpaid), Response.json(cheaper)],
    [discountPath]: (request) => {
      headers.push(request.headers.get('If-Match'));
      return Response.json(cheaper);
    },
  });
  const dialog = await openUnpaid();

  await userEvent.click(await dialog.findByRole('button', { name: 'Take it off' }));
  expect(await dialog.findByText('Enter a whole number from 1 to 100.')).toBeVisible();
  expect(dialog.getByText('Say why, in up to 160 characters.')).toBeVisible();
  await userEvent.type(dialog.getByLabelText('Percent off'), '10');
  await userEvent.type(dialog.getByLabelText('Reason'), 'Waited too long');
  await userEvent.click(dialog.getByRole('button', { name: 'Take it off' }));

  expect(await dialog.findByText('The customer now pays $22.48.')).toBeVisible();
  expect(sent.find(({ method }) => method === 'POST')?.body).toEqual({
    percent: 10,
    amountOff: null,
    reason: 'Waited too long',
  });
  expect(headers).toEqual(['"12"']);
  expect(dialog.getByText('Discount (Waited too long)')).toBeVisible();
  expect(dialog.getByLabelText('Percent off')).toHaveValue('');
});

test('staff take an amount off', async () => {
  const sent = board([kitchen([])], {
    [listPath]: Response.json(page([summary(12, '"12"')])),
    [detailsPath]: Response.json(unpaid),
    [discountPath]: Response.json(unpaid),
  });
  const dialog = await openUnpaid();
  await userEvent.click(await dialog.findByRole('radio', { name: 'An amount' }));
  await userEvent.type(dialog.getByLabelText('Amount off (USD)'), '5.50');
  await userEvent.type(dialog.getByLabelText('Reason'), 'Cold food{Enter}');

  await waitFor(() =>
    expect(sent.find(({ method }) => method === 'POST')?.body).toEqual({
      percent: null,
      amountOff: usd(550),
      reason: 'Cold food',
    }),
  );
});

test('an order that was paid meanwhile keeps its price, and says so', async () => {
  board([kitchen([])], {
    [listPath]: [Response.json(page([summary(12, '"12"')])), Response.json(page([]))],
    [detailsPath]: [Response.json(unpaid), Response.json({ ...details, etag: '"13"' })],
    [discountPath]: problem(409, 'order.moved', {
      detail: 'This order no longer waits for its payment, so its price stays.',
    }),
  });
  const dialog = await openUnpaid();
  await userEvent.type(await dialog.findByLabelText('Percent off'), '10');
  await userEvent.type(dialog.getByLabelText('Reason'), 'Late{Enter}');

  await waitFor(() => expect(dialog.queryByLabelText('Percent off')).not.toBeInTheDocument());
  expect(dialog.getByText(/so its price stays/)).toBeVisible();
});

test('a change since the order was opened is looked at first', async () => {
  board([kitchen([])], {
    [listPath]: Response.json(page([summary(12, '"12"')])),
    [detailsPath]: [Response.json(unpaid), Response.json({ ...unpaid, etag: '"13"' })],
    [discountPath]: problem(412, 'request.precondition_failed'),
  });
  const dialog = await openUnpaid();
  await userEvent.type(await dialog.findByLabelText('Percent off'), '10');
  await userEvent.type(dialog.getByLabelText('Reason'), 'Late{Enter}');

  await userEvent.click(await dialog.findByRole('button', { name: 'Reload' }));
  await waitFor(() =>
    expect(dialog.queryByRole('button', { name: 'Reload' })).not.toBeInTheDocument(),
  );
  expect(dialog.getByRole('button', { name: 'Take it off' })).toBeEnabled();
});

test.each([
  ['the order changed while it was typed', () => problem(412, 'request.precondition_failed')],
  [
    'the first answer was lost',
    () => {
      throw new TypeError('Failed to fetch');
    },
  ],
])('a discount goes to the order as staff saw it, though %s', async (_, first) => {
  const headers: (string | null)[] = [];
  const later = { ...unpaid, etag: '"13"' };
  board([kitchen([])], {
    [listPath]: [
      Response.json(page([summary(12, '"12"')])),
      Response.json(page([summary(12, '"13"')])),
    ],
    [detailsPath]: [Response.json(unpaid), Response.json(later)],
    [discountPath]: (request) => {
      headers.push(request.headers.get('If-Match'));
      return headers.length === 1 ? first() : problem(412, 'request.precondition_failed');
    },
  });
  const dialog = await openUnpaid();
  await userEvent.type(await dialog.findByLabelText('Percent off'), '10');
  act(() => live.change({ orderId: 'order-12', status: 'awaitingPayment', etag: '"13"' }));
  await userEvent.type(dialog.getByLabelText('Reason'), 'Late{Enter}');
  await waitFor(() => expect(headers).toEqual(['"12"']));
  if (!dialog.queryByRole('button', { name: 'Reload' })) {
    await dialog.findByText(/may have been saved/);
    await userEvent.click(dialog.getByRole('button', { name: 'Take it off' }));
    await waitFor(() => expect(headers).toEqual(['"12"', '"12"']));
  }

  await userEvent.click(await dialog.findByRole('button', { name: 'Reload' }));
  await waitFor(() =>
    expect(dialog.queryByRole('button', { name: 'Reload' })).not.toBeInTheDocument(),
  );
  await userEvent.click(dialog.getByRole('button', { name: 'Take it off' }));
  await waitFor(() => expect(headers.at(-1)).toBe('"13"'));
});

const cancellable = { ...unpaid, nextStatuses: ['cancelled' as const] };

async function cancelOrder(dialog: Awaited<ReturnType<typeof openUnpaid>>) {
  await userEvent.click(await dialog.findByRole('button', { name: 'Cancel order' }));
  const sure = within(await screen.findByRole('dialog', { name: 'Cancel order 12?' }));
  await userEvent.click(sure.getByRole('button', { name: 'Cancel order' }));
}

test('staff cancel an order nobody paid, once they are sure', async () => {
  const cancelled = { ...unpaid, status: 'cancelled' as const, nextStatuses: [], etag: '"13"' };
  const sent = board([kitchen([])], {
    [listPath]: [Response.json(page([summary(12, '"12"')])), Response.json(page([]))],
    [detailsPath]: [Response.json(cancellable), Response.json(cancelled)],
    [statusPath]: Response.json(cancelled),
  });
  const dialog = await openUnpaid();
  await userEvent.click(await dialog.findByRole('button', { name: 'Cancel order' }));
  await userEvent.click(await screen.findByRole('button', { name: 'Keep it' }));
  expect(sent.some(({ method }) => method === 'POST')).toBe(false);

  await cancelOrder(dialog);

  const said = await dialog.findByText('Order 12 is cancelled. Nothing was charged.');
  await waitFor(() => expect(said).toHaveFocus());
  expect(sent.find(({ method }) => method === 'POST')?.body).toEqual({
    status: 'cancelled',
    expectedStatus: 'awaitingPayment',
  });
  expect(dialog.queryByRole('button', { name: 'Cancel order' })).not.toBeInTheDocument();
});

test('an order that is being paid is not cancelled, and staff hear why', async () => {
  const detail = "The customer has paid, or is paying right now, so it can't be cancelled.";
  board([kitchen([])], {
    [listPath]: Response.json(page([summary(12, '"12"')])),
    [detailsPath]: Response.json(cancellable),
    [statusPath]: problem(409, 'order.payment_started', { detail }),
  });
  const dialog = await openUnpaid();
  await cancelOrder(dialog);

  expect(await dialog.findByText(detail)).toBeVisible();
  expect(dialog.getByRole('button', { name: 'Cancel order' })).toHaveFocus();
});

test('without the permission to change orders none can be cancelled', async () => {
  board([kitchen([])], {
    [listPath]: Response.json(page([summary(12, '"12"')])),
    [detailsPath]: Response.json({ ...cancellable, canChange: false }),
  });
  const dialog = await openUnpaid();
  expect(await dialog.findByText('555 0100')).toBeVisible();
  expect(dialog.queryByRole('button', { name: 'Cancel order' })).not.toBeInTheDocument();
});

test('a refund that stays on its way is not asked about for ever', async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  const refund = {
    id: 'r1',
    status: 'pending' as const,
    amount: usd(500),
    tax: usd(0),
    tip: usd(0),
    reason: 'late' as const,
    note: null,
    at: '2026-12-24T18:00:00Z',
    byName: null,
    lines: [],
  };
  const sent = board([kitchen([order(12)])], {
    [detailsPath]: Response.json({ ...details, refunds: [refund] }),
  });
  await userEvent.click((await column('New')).getByRole('button', { name: 'Details of order 12' }));
  await screen.findByText('On its way');
  const asked = () => sent.filter(({ path }) => path.endsWith('/order-12')).length;
  await act(() => vi.advanceTimersByTimeAsync(5 * 60_000));
  expect(asked()).toBeGreaterThan(20);
  await act(() => vi.advanceTimersByTimeAsync(10 * 60_000));
  const inAll = asked();
  await act(() => vi.advanceTimersByTimeAsync(10 * 60_000));
  expect(asked()).toBe(inAll);
});

test('without the permission nothing can be taken off', async () => {
  board([kitchen([])], {
    [listPath]: Response.json(page([summary(12, '"12"')])),
    [detailsPath]: Response.json({ ...unpaid, canDiscount: false }),
  });
  const dialog = await openUnpaid();
  expect(await dialog.findByText('555 0100')).toBeVisible();
  expect(dialog.queryByRole('button', { name: 'Take it off' })).not.toBeInTheDocument();
});
