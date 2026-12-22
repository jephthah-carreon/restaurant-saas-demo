import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { austin, chicago, open, owner, problem, serve, signedOutReply } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const paymentsOwner = { ...owner, permissions: ['settings.read', 'payments.settings.write'] };
const me = { 'GET /api/backoffice/me': Response.json(paymentsOwner) };
const path = '/api/backoffice/payments';
const notice =
  "Demo: payments go to the platform's test account. In production each restaurant would connect its own Stripe account.";
const settings = (store: { id: string; name: string }, extra: Record<string, unknown> = {}) => ({
  storeId: store.id,
  storeName: store.name,
  webCard: true,
  webWallets: true,
  posCash: true,
  posCard: true,
  kioskCard: true,
  tipsEnabled: false,
  tipPercentages: [10, 15, 20],
  surchargeBasisPoints: 0,
  deliveryFeeMinor: 0,
  saved: false,
  etag: '"AAAAAAAAAAA="',
  ...extra,
});
const page = (stores: unknown[], extra: Record<string, unknown> = {}) =>
  Response.json({
    account: { market: 'us', provider: 'Stripe', mode: 'test', currency: 'USD' },
    currency: 'USD',
    notice,
    stores,
    canChange: true,
    readOnlyReason: null,
    ...extra,
  });
const section = (name: string) => screen.findByRole('region', { name }, wait);

test('the page shows the honest label, the account and each store at its defaults', async () => {
  serve({ ...me, [`GET ${path}`]: page([settings(austin), settings(chicago)]) });
  open('/manage/settings/payments');

  const chicagoSection = await section('Chicago');
  expect(screen.getByText(notice)).toBeVisible();
  expect(screen.getByText(/Payments go through Stripe in test mode, in USD/)).toBeVisible();
  expect(within(chicagoSection).getByLabelText('Storefront: cards')).toBeChecked();
  expect(within(chicagoSection).getByLabelText('Tip choices (%)')).toHaveValue('10, 15, 20');
  expect(within(chicagoSection).getByLabelText('Delivery fee (USD)')).toHaveValue('0.00');
  expect(within(chicagoSection).getByText(/they are the defaults/)).toBeVisible();
  expect(screen.getByRole('link', { name: 'Payments' })).toHaveAttribute('aria-current', 'page');
});

test('saving sends the store ETag and the amounts in minor units and basis points', async () => {
  const user = userEvent.setup();
  let ifMatch: string | null = null;
  const saved = settings(chicago, {
    tipsEnabled: true,
    tipPercentages: [18, 20],
    surchargeBasisPoints: 150,
    deliveryFeeMinor: 499,
    saved: true,
    etag: '"etag-2"',
  });
  const sent = serve({
    ...me,
    [`GET ${path}`]: [page([settings(chicago)]), page([saved])],
    [`PUT ${path}/stores/${chicago.id}`]: (request) => {
      ifMatch = request.headers.get('If-Match');
      return Response.json(saved);
    },
  });
  open('/manage/settings/payments');

  const form = await section('Chicago');
  await user.click(within(form).getByLabelText('Offer a tip'));
  await user.clear(within(form).getByLabelText('Tip choices (%)'));
  await user.type(within(form).getByLabelText('Tip choices (%)'), '18, 20');
  await user.clear(within(form).getByLabelText('Card surcharge (%)'));
  await user.type(within(form).getByLabelText('Card surcharge (%)'), '1.5');
  await user.clear(within(form).getByLabelText('Delivery fee (USD)'));
  await user.type(within(form).getByLabelText('Delivery fee (USD)'), '4.99');
  await user.click(within(form).getByRole('button', { name: 'Save Chicago' }));

  expect(await screen.findByText('Chicago payment settings saved.')).toHaveFocus();
  expect(ifMatch).toBe('"AAAAAAAAAAA="');
  expect(sent.find(({ method }) => method === 'PUT')?.body).toEqual({
    webCard: true,
    webWallets: true,
    posCash: true,
    posCard: true,
    kioskCard: true,
    tipsEnabled: true,
    tipPercentages: [18, 20],
    surchargeBasisPoints: 150,
    deliveryFeeMinor: 499,
  });
  await waitFor(async () =>
    expect(within(await section('Chicago')).getByLabelText('Delivery fee (USD)')).toHaveValue(
      '4.99',
    ),
  );
});

test('the form checks the rules before sending', async () => {
  const user = userEvent.setup();
  const sent = serve({ ...me, [`GET ${path}`]: page([settings(chicago)]) });
  open('/manage/settings/payments');

  const form = await section('Chicago');
  await user.click(within(form).getByLabelText('Storefront: cards'));
  await user.click(within(form).getByLabelText('Storefront: wallets (Apple Pay, Google Pay)'));
  await user.click(within(form).getByRole('button', { name: 'Save Chicago' }));
  expect(await within(form).findByText(/needs at least one way to pay/)).toBeVisible();
  await user.click(within(form).getByLabelText('Storefront: cards'));
  await user.clear(within(form).getByLabelText('Tip choices (%)'));
  await user.type(within(form).getByLabelText('Tip choices (%)'), '10, 10, 60, 5');
  await user.clear(within(form).getByLabelText('Card surcharge (%)'));
  await user.type(within(form).getByLabelText('Card surcharge (%)'), '10.5');
  await user.click(within(form).getByRole('button', { name: 'Save Chicago' }));

  expect(await within(form).findByText(/Enter one to 3 different tips/)).toBeVisible();
  expect(within(form).getByText('Enter a card surcharge from 0 to 10%.')).toBeVisible();
  expect(sent.some(({ method }) => method === 'PUT')).toBe(false);
});

test('a field error from the API shows on its field', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: page([settings(chicago)]),
    [`PUT ${path}/stores/${chicago.id}`]: problem(400, 'request.invalid', {
      errors: { DeliveryFeeMinor: ['Enter a delivery fee from 0 to 100.00.'] },
    }),
  });
  open('/manage/settings/payments');

  const form = await section('Chicago');
  await user.click(within(form).getByRole('button', { name: 'Save Chicago' }));

  expect(await within(form).findByText('Enter a delivery fee from 0 to 100.00.')).toBeVisible();
  expect(within(form).getByLabelText('Delivery fee (USD)')).toHaveFocus();
});

test('someone else saving first offers a reload that brings their change in', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: [
      page([settings(chicago)]),
      page([settings(chicago, { deliveryFeeMinor: 300, saved: true, etag: '"etag-3"' })]),
    ],
    [`PUT ${path}/stores/${chicago.id}`]: problem(412, 'request.precondition_failed'),
  });
  open('/manage/settings/payments');

  await user.click(within(await section('Chicago')).getByRole('button', { name: 'Save Chicago' }));
  expect(await screen.findByRole('button', { name: 'Reload' })).toHaveFocus();
  await user.click(screen.getByRole('button', { name: 'Reload' }));

  await waitFor(async () =>
    expect(within(await section('Chicago')).getByLabelText('Delivery fee (USD)')).toHaveValue(
      '3.00',
    ),
  );
  expect(screen.queryByText(/Someone changed these settings/)).toBeNull();
  expect(within(await section('Chicago')).getByLabelText('Storefront: cards')).toHaveFocus();
});

test('a member who cannot change payment settings sees them read-only with the reason', async () => {
  serve({
    'GET /api/backoffice/me': Response.json({ ...owner, permissions: ['settings.read'] }),
    [`GET ${path}`]: page([settings(chicago)], {
      canChange: false,
      readOnlyReason: "Your role can't change payment settings.",
    }),
  });
  open('/manage/settings/payments');

  const form = await section('Chicago');
  expect(screen.getByText("Your role can't change payment settings.")).toBeVisible();
  expect(within(form).getByLabelText('Storefront: cards')).toBeDisabled();
  expect(within(form).queryByRole('button', { name: 'Save Chicago' })).toBeNull();
});

test('a refusal that is not about a field shows above the form and reloads the page', async () => {
  const user = userEvent.setup();
  const reason = "This is a shared demo restaurant, so its payment settings can't be changed.";
  const sent = serve({
    ...me,
    [`GET ${path}`]: page([settings(chicago)]),
    [`PUT ${path}/stores/${chicago.id}`]: problem(409, 'tenant.seeded', { detail: reason }),
  });
  open('/manage/settings/payments');

  const form = await section('Chicago');
  await user.click(within(form).getByRole('button', { name: 'Save Chicago' }));

  expect(await within(form).findByText(reason)).toBeVisible();
  await waitFor(() =>
    expect(
      sent.filter(({ method, path: sentPath }) => method === 'GET' && sentPath === path),
    ).toHaveLength(2),
  );
});

test('a session that ended while saving goes to sign-in', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: page([settings(chicago)]),
    [`PUT ${path}/stores/${chicago.id}`]: signedOutReply(),
  });
  const { history } = open('/manage/settings/payments');

  await user.click(within(await section('Chicago')).getByRole('button', { name: 'Save Chicago' }));

  await waitFor(() => expect(history.location.pathname).toBe('/manage/sign-in'));
  expect(await screen.findByLabelText('Email')).toBeVisible();
});

test('the nav hides payments from a member without settings.read', async () => {
  serve({
    'GET /api/backoffice/me': Response.json({ ...owner, permissions: [] }),
    'GET /api/backoffice/notices': Response.json({ notices: [] }),
  });
  open('/manage/');

  expect(await screen.findByRole('link', { name: 'Home' }, wait)).toBeVisible();
  expect(screen.queryByRole('link', { name: 'Payments' })).toBeNull();
});

test('a refused save keeps the typed values and the message when the page reloads underneath', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: [
      page([settings(chicago)]),
      page([settings(chicago, { deliveryFeeMinor: 300, saved: true, etag: '"etag-9"' })]),
    ],
    [`PUT ${path}/stores/${chicago.id}`]: problem(409, 'request.conflict', {
      detail:
        "Someone saved this store's payment settings at the same time. Reload them and try again.",
    }),
  });
  open('/manage/settings/payments');

  const form = await section('Chicago');
  await user.clear(within(form).getByLabelText('Delivery fee (USD)'));
  await user.type(within(form).getByLabelText('Delivery fee (USD)'), '7.50');
  await user.click(within(form).getByRole('button', { name: 'Save Chicago' }));

  expect(await within(form).findByText(/at the same time/)).toBeVisible();
  await waitFor(() =>
    expect(
      sent.filter(({ method, path: sentPath }) => method === 'GET' && sentPath === path),
    ).toHaveLength(2),
  );
  expect(within(await section('Chicago')).getByText(/at the same time/)).toBeVisible();
  expect(within(await section('Chicago')).getByLabelText('Delivery fee (USD)')).toHaveValue('7.50');
});

test('the storefront rule is announced and tied to the ways to pay', async () => {
  const user = userEvent.setup();
  serve({ ...me, [`GET ${path}`]: page([settings(chicago)]) });
  open('/manage/settings/payments');

  const form = await section('Chicago');
  await user.click(within(form).getByLabelText('Storefront: cards'));
  await user.click(within(form).getByLabelText('Storefront: wallets (Apple Pay, Google Pay)'));
  await user.click(within(form).getByRole('button', { name: 'Save Chicago' }));

  const alert = await within(form).findByRole('alert');
  expect(alert).toHaveTextContent(/needs at least one way to pay/);
  expect(within(form).getByRole('group', { name: 'Ways to pay' })).toHaveAccessibleDescription(
    /needs at least one way to pay/,
  );
});

test('amounts are labelled in the restaurant currency', async () => {
  serve({
    ...me,
    [`GET ${path}`]: page([settings(chicago)], {
      account: { market: 'au', provider: 'Stripe', mode: 'test', currency: 'AUD' },
      currency: 'NZD',
    }),
  });
  open('/manage/settings/payments');

  expect(within(await section('Chicago')).getByLabelText('Delivery fee (NZD)')).toBeVisible();
  expect(screen.getByText(/in NZD/)).toBeVisible();
});

test('a stale warning in one store leaves focus on the saved message of another', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: page([settings(austin), settings(chicago)]),
    [`PUT ${path}/stores/${austin.id}`]: problem(412, 'request.precondition_failed'),
    [`PUT ${path}/stores/${chicago.id}`]: Response.json(
      settings(chicago, { saved: true, etag: '"etag-5"' }),
    ),
  });
  open('/manage/settings/payments');

  await user.click(within(await section('Austin')).getByRole('button', { name: 'Save Austin' }));
  expect(
    await within(await section('Austin')).findByRole('button', { name: 'Reload' }),
  ).toHaveFocus();
  await user.click(within(await section('Chicago')).getByRole('button', { name: 'Save Chicago' }));

  expect(await screen.findByText('Chicago payment settings saved.')).toHaveFocus();
});
