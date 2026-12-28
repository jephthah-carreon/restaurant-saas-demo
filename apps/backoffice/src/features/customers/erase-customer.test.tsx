import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, expect, test } from 'vitest';
import { austin, open, owner, problem, serve } from '../../test/serve';

const me = { ...owner, permissions: ['customers.read', 'customers.erase', 'orders.read'] };
const customerPath = 'GET /api/backoffice/customers/c-1';
const erasePath = 'POST /api/backoffice/customers/c-1/erase';
const signInPath = 'POST /api/auth/sign-in';

const dana = {
  id: 'c-1',
  name: 'Dana Rivers',
  email: 'dana@example.test',
  phone: '555 0188',
  marketingConsent: true,
  isErased: false,
  eraseRefusal: null,
  orderCount: 3,
  firstOrderAt: '2026-11-02T06:00:00Z',
  lastOrderAt: '2026-12-20T06:00:00Z',
};
const erased = { ...dana, name: null, email: null, phone: null, isErased: true };
const done = () => new Response(null, { status: 204 });
const stepUp = () => problem(403, 'auth.step_up_required');
const signedIn = () => Response.json({ displayName: 'Olive Owner' });

function start(routes: Parameters<typeof serve>[0], as = me) {
  const sent = serve({
    'GET /api/backoffice/me': Response.json(as),
    'GET /api/backoffice/customers/c-1/orders': Response.json({ orders: [], nextCursor: null }),
    [customerPath]: [Response.json(dana), Response.json(erased)],
    ...routes,
  });
  open('/manage/customers/c-1');
  return sent;
}

const eraseButton = () => screen.findByRole('button', { name: 'Erase details' });

async function confirm() {
  await userEvent.click(await eraseButton());
  const dialog = within(await screen.findByRole('dialog', { name: 'Erase Dana Rivers?' }));
  await userEvent.click(dialog.getByRole('button', { name: 'Erase details' }));
}

async function signIn() {
  const dialog = within(await screen.findByRole('dialog', { name: 'Confirm it’s you' }));
  await userEvent.type(dialog.getByLabelText('Email'), 'olive@example.test');
  await userEvent.type(dialog.getByLabelText('Password'), 'a password');
  await userEvent.click(dialog.getByRole('button', { name: 'Sign in' }));
}

const erases = (sent: ReturnType<typeof serve>) =>
  sent.filter(({ path }) => path.endsWith('/erase')).length;

beforeEach(() => localStorage.clear());

test('it says what goes and what stays, and leaves everything when the answer is no', async () => {
  const sent = start({});

  await userEvent.click(await eraseButton());
  const dialog = within(await screen.findByRole('dialog', { name: 'Erase Dana Rivers?' }));
  expect(dialog.getByText(/name, email address, phone number/)).toBeVisible();
  expect(dialog.getByText(/reasons staff gave for discounts/)).toBeVisible();
  expect(dialog.getByText(/links to follow an order stop working/)).toBeVisible();
  expect(
    dialog.getByText(
      /audit log keeps the reasons for discounts, and the internet address and browser/,
    ),
  ).toBeVisible();
  expect(dialog.getByText(/amounts, items, taxes and payments stay/)).toBeVisible();
  await userEvent.click(dialog.getByRole('button', { name: 'Cancel' }));

  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(erases(sent)).toBe(0);
});

test('once erased the page says so and has nothing left to erase', async () => {
  start({ [erasePath]: done() });

  await confirm();

  expect(await screen.findByRole('heading', { name: 'Erased customer' })).toBeVisible();
  await waitFor(() => expect(screen.getByText('The details are erased.')).toHaveFocus());
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Erase details' })).not.toBeInTheDocument();
  expect(screen.queryByText('dana@example.test')).not.toBeInTheDocument();
});

test('the details go from the page also when reading the customer again fails', async () => {
  start({
    [erasePath]: done(),
    [customerPath]: [Response.json(dana), problem(503, 'unavailable')],
  });

  await confirm();

  expect(await screen.findByRole('heading', { name: 'Erased customer' })).toBeVisible();
  expect(screen.queryByText('dana@example.test')).not.toBeInTheDocument();
});

test('a sign-in that is too old asks for a new one, and then erases', async () => {
  const sent = start({ [erasePath]: [stepUp(), done()], [signInPath]: signedIn() });

  await confirm();
  await signIn();

  expect(await screen.findByRole('heading', { name: 'Erased customer' })).toBeVisible();
  expect(erases(sent)).toBe(2);
});

test('signing in as someone else erases nothing', async () => {
  const sent = start({
    'GET /api/backoffice/me': [
      Response.json(me),
      Response.json({ ...me, membershipId: 'someone-else', displayName: 'Max Manager' }),
    ],
    [erasePath]: [stepUp(), done()],
    [signInPath]: signedIn(),
  });

  await confirm();
  await signIn();

  expect(await screen.findByText('Max Manager')).toBeVisible();
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(erases(sent)).toBe(1);
});

test('an order under way is told in the dialog, and can be tried again', async () => {
  start({
    [erasePath]: [
      problem(409, 'customer.order_under_way', {
        detail: 'One of their orders isn’t finished.',
      }),
      done(),
    ],
  });

  await confirm();
  const dialog = within(screen.getByRole('dialog'));
  expect(await dialog.findByText('One of their orders isn’t finished.')).toBeVisible();
  await userEvent.click(dialog.getByRole('button', { name: 'Erase details' }));

  expect(await screen.findByRole('heading', { name: 'Erased customer' })).toBeVisible();
});

test('where nobody can erase the page says why instead', async () => {
  start({ [customerPath]: Response.json({ ...dana, eraseRefusal: 'Visitors share this one.' }) });

  expect(await screen.findByText('Visitors share this one.')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Erase details' })).not.toBeInTheDocument();
});

test.each([
  ['without the permission', { ...me, permissions: ['customers.read'] }],
  ['in some of the stores', { ...me, stores: { ...me.stores, allStores: false, open: [austin] } }],
])('a member %s has no such button', async (_, member) => {
  start({}, member);

  expect(await screen.findByText('dana@example.test')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Erase details' })).not.toBeInTheDocument();
});
