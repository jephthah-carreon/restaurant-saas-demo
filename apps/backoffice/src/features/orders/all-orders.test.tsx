import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, expect, test } from 'vitest';
import { details, page, summary } from '../../test/orders';
import { austin, open, owner, problem, serve } from '../../test/serve';

const listPath = `GET /api/backoffice/stores/${austin.id}/orders`;
const me = {
  ...owner,
  permissions: ['orders.read'],
  stores: { allStores: true, storeIds: [], open: [austin] },
};

/** Opens the list and collects what each read asked for. */
function openList(replies: Response[], routes: Parameters<typeof serve>[0] = {}) {
  const asked: string[] = [];
  serve({
    'GET /api/backoffice/me': Response.json(me),
    [listPath]: (request) => {
      asked.push(new URL(request.url).search);
      return (replies.length > 1 ? replies.shift()! : replies[0]!).clone();
    },
    ...routes,
  });
  open('/manage/orders/all');
  return asked;
}

const row = async (name: string) =>
  within((await screen.findByRole('button', { name })).closest('tr')!);

beforeEach(() => localStorage.clear());

test('every order stands in the list with its day, customer, status, payment and total', async () => {
  openList([
    Response.json(
      page([
        { ...summary(12, '"12"'), status: 'completed', paymentStatus: 'partiallyRefunded' },
        { ...summary(11, '"11"'), customerName: null, detailsErased: true },
      ]),
    ),
  ]);

  const partly = await row('Order 12');
  expect(partly.getByText('Dec 24, 2026')).toBeInTheDocument();
  expect(partly.getByText('Sam Diaz')).toBeInTheDocument();
  expect(partly.getByText('Completed')).toBeInTheDocument();
  expect(partly.getByText('Partly refunded')).toBeInTheDocument();
  expect(partly.getByText('$24.65')).toBeInTheDocument();
  expect((await row('Order 11')).getByText('Waiting for payment')).toBeInTheDocument();
  expect((await row('Order 11')).getByText('Erased customer')).toBeInTheDocument();
  expect(screen.getByRole('heading', { level: 1, name: 'All orders at Austin' })).toBeVisible();
  expect(screen.getByText('2 orders')).toBeInTheDocument();
});

test('a search with filters asks for just those, and can be taken away again', async () => {
  const asked = openList([
    Response.json(page([summary(12, '"12"')])),
    Response.json(page([])),
    Response.json(page([summary(12, '"12"')])),
  ]);
  await row('Order 12');

  await userEvent.type(screen.getByLabelText('Order number or customer'), ' diaz ');
  await userEvent.selectOptions(screen.getByLabelText('Status'), 'Cancelled');
  await userEvent.type(screen.getByLabelText('From'), '2026-12-01');
  await userEvent.click(screen.getByRole('button', { name: 'Search' }));

  expect(await screen.findByText('No orders match.')).toBeVisible();
  expect(new URLSearchParams(asked[1])).toEqual(
    new URLSearchParams({ search: 'diaz', status: 'cancelled', from: '2026-12-01' }),
  );
  await userEvent.click(screen.getByRole('button', { name: 'Show all orders' }));
  await row('Order 12');
  expect(asked.at(-1)).toBe('');
  expect(screen.getByLabelText('Order number or customer')).toHaveValue('');
});

test('an order whose refund failed says so, and can be searched for', async () => {
  const asked = openList([
    Response.json(page([{ ...summary(12, '"12"'), paymentStatus: 'paid', refundFailed: true }])),
  ]);
  expect((await row('Order 12')).getByText('Refund failed')).toBeInTheDocument();

  await userEvent.click(screen.getByRole('checkbox', { name: 'Only failed refunds' }));
  await userEvent.click(screen.getByRole('button', { name: 'Search' }));

  await waitFor(() => expect(asked.at(-1)).toBe('?refundFailed=true'));
});

test('the same search again asks again', async () => {
  const asked = openList([
    Response.json(page([])),
    Response.json(page([])),
    Response.json(page([summary(57, '"57"')])),
  ]);
  await screen.findByText('No orders yet.');
  await userEvent.type(screen.getByLabelText('Order number or customer'), '57{Enter}');
  await screen.findByText('No orders match.');
  await userEvent.click(screen.getByRole('button', { name: 'Search' }));

  await row('Order 57');
  expect(asked).toEqual(['', '?search=57', '?search=57']);
});

test('orders that could not be read again say so', async () => {
  openList([Response.json(page([summary(12, '"12"')])), problem(500, 'server.error')]);
  await row('Order 12');
  await userEvent.click(screen.getByRole('button', { name: 'Search' }));

  expect(
    await screen.findByText(/these may be out of date/, undefined, { timeout: 8_000 }),
  ).toBeVisible();
  await row('Order 12');
}, 15_000);

test('a last day before the first is refused before it is asked', async () => {
  const asked = openList([Response.json(page([summary(12, '"12"')]))]);
  await row('Order 12');

  await userEvent.type(screen.getByLabelText('From'), '2026-12-02');
  await userEvent.type(screen.getByLabelText('To'), '2026-12-01');
  await userEvent.click(screen.getByRole('button', { name: 'Search' }));

  expect(await screen.findByText("The last day can't be before the first.")).toBeVisible();
  expect(asked).toHaveLength(1);
});

test('older orders come when asked for', async () => {
  const asked = openList([
    Response.json({ ...page([summary(12, '"12"')]), nextCursor: 'older' }),
    Response.json(page([summary(11, '"11"')])),
  ]);
  expect(await screen.findByText('The latest order')).toBeInTheDocument();

  await userEvent.click(screen.getByRole('button', { name: 'Load more' }));

  await row('Order 11');
  await row('Order 12');
  expect(asked[1]).toBe('?cursor=older');
  expect(screen.queryByRole('button', { name: 'Load more' })).not.toBeInTheDocument();
  expect(screen.getByText('2 orders')).toHaveFocus();
});

test.each([
  ['at first', [problem(404, 'request.not_found')]],
  [
    'when older orders are asked for',
    [
      Response.json({ ...page([summary(12, '"12"')]), nextCursor: 'older' }),
      problem(404, 'request.not_found'),
    ],
  ],
])('a store that is gone %s says so', async (_, replies) => {
  openList(replies);
  if (replies.length > 1) {
    await userEvent.click(await screen.findByRole('button', { name: 'Load more' }));
  }

  expect(await screen.findByText('This store is no longer one of yours.')).toBeVisible();
  expect(screen.getByRole('button', { name: 'Show my stores' })).toBeVisible();
  expect(screen.queryByRole('table')).not.toBeInTheDocument();
});

test('a list that does not load can be tried again', async () => {
  // The app asks once more by itself.
  openList([
    problem(500, 'server.error'),
    problem(500, 'server.error'),
    Response.json(page([summary(12, '"12"')])),
  ]);

  await userEvent.click(
    await screen.findByRole('button', { name: 'Try again' }, { timeout: 8_000 }),
  );

  await row('Order 12');
}, 15_000);

test('details show how it was paid and what went back, and what failed', async () => {
  const usd = (amount: number) => ({ amount, currency: 'USD' });
  const refund = {
    id: 'r1',
    status: 'succeeded' as const,
    amount: usd(500),
    tax: usd(38),
    tip: usd(0),
    reason: 'late' as const,
    note: 'Courier got lost',
    at: '2026-12-24T18:00:00Z',
    byName: 'Mia Chen',
    lines: [{ lineId: 'l1', quantity: 0, amount: usd(500) }],
  };
  openList([Response.json(page([summary(12, '"12"')]))], {
    [`GET /api/backoffice/stores/${austin.id}/orders/order-12`]: Response.json({
      ...details,
      refunded: usd(500),
      payments: [
        ...details.payments,
        { ...details.payments[0]!, state: 'unused' as const, cardLast4: '1881' },
        { ...details.payments[0]!, state: 'cancelled' as const, cardBrand: null, cardLast4: null },
      ],
      refunds: [
        refund,
        { ...refund, id: 'r2', status: 'pending' as const, reason: 'quality' as const, note: null },
        {
          ...refund,
          id: 'r3',
          status: 'failed' as const,
          reason: 'unusedPayment' as const,
          byName: null,
          note: null,
        },
      ],
    }),
  });

  await userEvent.click(await screen.findByRole('button', { name: 'Order 12' }));

  const dialog = within(await screen.findByRole('dialog', { name: 'Order 12' }));
  const paid = within(await dialog.findByRole('list', { name: 'Payment' }));
  expect(paid.getAllByRole('listitem')).toHaveLength(2);
  expect(paid.getByText(/Visa ending in 4242/)).toBeInTheDocument();
  expect(paid.getByText(/Came too late/)).toBeInTheDocument();
  const [done, pending, failed] = within(
    dialog.getByRole('list', { name: 'Money given back' }),
  ).getAllByRole('listitem');
  expect(done).toHaveTextContent('Given back');
  expect(done).toHaveTextContent('$5.00');
  expect(done).toHaveTextContent('Late, by Mia Chen');
  expect(done).toHaveTextContent('Courier got lost');
  expect(pending).toHaveTextContent('On its way');
  expect(failed).toHaveTextContent('Failed');
  expect(failed).toHaveTextContent('Give it back at the payment provider.');
});

test('the board leads to the list', async () => {
  openList([Response.json(page([]))], {
    [`GET /api/backoffice/stores/${austin.id}/orders/kitchen`]: Response.json({
      storeId: austin.id,
      storeName: austin.name,
      canChange: true,
      readOnlyReason: null,
      orders: [],
      hasMore: false,
      failedRefunds: 0,
    }),
  });
  await screen.findByText('No orders yet.');
  await userEvent.click(screen.getByRole('link', { name: 'Live board' }));
  await userEvent.click(await screen.findByRole('link', { name: 'All orders' }));

  await waitFor(() =>
    expect(screen.getByRole('heading', { level: 1, name: 'All orders at Austin' })).toBeVisible(),
  );
});
