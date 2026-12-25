import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, expect, test } from 'vitest';
import { details } from '../../test/orders';
import { zonedDateTime } from '../../shared/dates';
import { austin, chicago, open, owner, problem, serve } from '../../test/serve';

const me = { ...owner, permissions: ['customers.read', 'orders.read'] };
const searchPath = 'POST /api/backoffice/customers/search';

const dana = {
  id: 'c-1',
  name: 'Dana Rivers',
  email: 'dana@example.test',
  phone: '555 0188',
  marketingConsent: true,
  isErased: false,
  orderCount: 3,
  firstOrderAt: '2026-11-02T06:00:00Z',
  lastOrderAt: '2026-12-20T06:00:00Z',
};
const never = {
  ...dana,
  id: 'c-2',
  name: 'Lee',
  orderCount: 0,
  firstOrderAt: null,
  lastOrderAt: null,
};
const erased = { ...dana, id: 'c-3', name: null, email: null, phone: null, isErased: true };

const customers = (rows: unknown[], nextCursor: string | null = null) =>
  Response.json({ customers: rows, nextCursor });

const order = (number: number, store = austin) => ({
  id: 'order-12',
  storeId: store.id,
  storeName: store.name,
  number,
  businessDate: '2026-12-20',
  placedAt: '2026-12-20T06:00:00Z',
  type: 'pickup',
  status: 'completed',
  paymentStatus: 'paid',
  total: { amount: 2465, currency: 'USD' },
});

const orders = (rows: unknown[], nextCursor: string | null = null) =>
  Response.json({ orders: rows, nextCursor });

function start(path: string, routes: Parameters<typeof serve>[0], permissions = me.permissions) {
  const sent = serve({
    'GET /api/backoffice/me': Response.json({ ...me, permissions }),
    ...routes,
  });
  return { sent, ...open(`/manage/customers${path}`) };
}

const row = async (name: string) =>
  within((await screen.findByRole('link', { name })).closest('tr')!);

beforeEach(() => localStorage.clear());

test('the customers stand in the list with how often and when they ordered', async () => {
  start('', { [searchPath]: customers([dana, never, erased]) });

  const first = await row('Dana Rivers');
  for (const text of [
    'dana@example.test',
    '555 0188',
    '3',
    zonedDateTime(dana.firstOrderAt),
    zonedDateTime(dana.lastOrderAt),
  ]) {
    expect(first.getByText(text)).toBeInTheDocument();
  }
  expect((await row('Lee')).getAllByText('Never paid')).toHaveLength(2);
  await row('Erased customer');
  expect(screen.getByText('3 customers')).toBeInTheDocument();
});

test('a search is in no address, is there when coming back, and can be taken away', async () => {
  const { sent, history } = start('', {
    [searchPath]: customers([dana]),
    'GET /api/backoffice/customers/c-1': Response.json(dana),
    'GET /api/backoffice/customers/c-1/orders': orders([]),
  });
  await row('Dana Rivers');
  const field = () =>
    screen.getByRole('searchbox', { name: 'Name, email address or phone number' });

  await userEvent.type(field(), ' rivers {Enter}');
  await waitFor(() => expect(sent.at(-1)?.body).toEqual({ search: 'rivers' }));
  expect(history.location.href).toBe('/manage/customers');

  await userEvent.click(await screen.findByRole('link', { name: 'Dana Rivers' }));
  await screen.findByRole('heading', { level: 1, name: 'Dana Rivers' });
  expect(history.location.href).toBe('/manage/customers/c-1');
  await userEvent.click(
    within(screen.getByRole('navigation', { name: 'Breadcrumb' })).getByRole('link', {
      name: 'Customers',
    }),
  );
  await row('Dana Rivers');
  expect(field()).toHaveValue('rivers');

  await userEvent.click(screen.getByRole('button', { name: 'Show all customers' }));
  await waitFor(() => expect(sent.at(-1)?.body).toEqual({}));
  expect(field()).toHaveValue('');
  expect(field()).toHaveFocus();
});

test('nobody found and nobody yet are told apart', async () => {
  start('', { [searchPath]: customers([]) });

  const status = await screen.findByText('Nobody has ordered yet.');
  expect(status).toHaveRole('status');
  await userEvent.type(screen.getByRole('searchbox'), 'x{Enter}');
  expect(await screen.findByText('No customers match.')).toBe(status);
});

test('more customers come when asked for', async () => {
  const { sent } = start('', { [searchPath]: [customers([dana], 'next'), customers([never])] });
  expect(await screen.findByText('The latest customer')).toBeInTheDocument();

  await userEvent.click(screen.getByRole('button', { name: 'Load more' }));

  await row('Lee');
  await row('Dana Rivers');
  expect(sent.at(-1)?.body).toEqual({ cursor: 'next' });
  expect(screen.getByText('2 customers')).toHaveFocus();
});

test('customers that do not load can be asked for again', async () => {
  start('', {
    [searchPath]: [problem(500, 'server.error'), problem(500, 'server.error'), customers([dana])],
  });

  await userEvent.click(
    await screen.findByRole('button', { name: 'Try again' }, { timeout: 8_000 }),
  );

  await row('Dana Rivers');
}, 15_000);

test('a customer has their details and their orders, which open', async () => {
  start('/c-1', {
    'GET /api/backoffice/customers/c-1': Response.json(dana),
    'GET /api/backoffice/customers/c-1/orders': orders([order(12), order(7, chicago)]),
    [`GET /api/backoffice/stores/${austin.id}/orders/order-12`]: Response.json(details),
  });

  expect(await screen.findByRole('heading', { level: 1, name: 'Dana Rivers' })).toBeVisible();
  expect(screen.getByText('Agreed')).toBeInTheDocument();
  expect(await screen.findByRole('button', { name: 'Order 7 at Chicago' })).toBeVisible();
  await userEvent.click(screen.getByRole('button', { name: 'Order 12 at Austin' }));

  expect(
    await within(await screen.findByRole('dialog')).findByText('Classic burger', { exact: false }),
  ).toBeVisible();

  await userEvent.keyboard('{Escape}');
  await waitFor(() => {
    expect(screen.getByRole('button', { name: /^Order 12 at/ })).toHaveFocus();
  });
});

test('without the permission for orders they are listed but do not open', async () => {
  start(
    '/c-1',
    {
      'GET /api/backoffice/customers/c-1': Response.json(dana),
      'GET /api/backoffice/customers/c-1/orders': orders([order(12)]),
    },
    ['customers.read'],
  );

  expect(await screen.findByText('#12')).toBeVisible();
  expect(screen.queryByRole('button', { name: /^Order 12/ })).not.toBeInTheDocument();
});

test('an erased customer has a page without details', async () => {
  start('/c-3', {
    'GET /api/backoffice/customers/c-3': Response.json(erased),
    'GET /api/backoffice/customers/c-3/orders': orders([]),
  });

  expect(await screen.findByRole('heading', { level: 1, name: 'Erased customer' })).toBeVisible();
  expect(screen.getByText('The details of this customer were erased.')).toBeVisible();
  expect(screen.queryByText('Marketing')).not.toBeInTheDocument();
  expect(await screen.findByText('No orders in your stores.')).toBeVisible();
});

test('a customer who is not there says so', async () => {
  start('/c-9', { 'GET /api/backoffice/customers/c-9': problem(404, 'request.not_found') });

  expect(await screen.findByText('There is no customer here.')).toBeVisible();
});

test('without the permission there are no customers, nor a way to them', async () => {
  start('', {}, ['orders.read']);

  expect(await screen.findByRole('navigation', { name: 'Back office' })).toBeVisible();
  expect(screen.queryByRole('link', { name: 'Customers' })).not.toBeInTheDocument();
  expect(screen.queryByRole('searchbox')).not.toBeInTheDocument();
});
