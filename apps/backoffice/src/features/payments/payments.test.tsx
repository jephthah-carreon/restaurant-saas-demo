import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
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
  deliveryFeeMinor: 0,
  surcharge: null,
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
  expect(within(chicagoSection).getByLabelText(/^Storefront: wallets/)).toBeChecked();
  expect(within(chicagoSection).getByLabelText('Tip choices (%)')).toHaveValue('10, 15, 20');
  expect(within(chicagoSection).getByLabelText('Delivery fee (USD)')).toHaveValue('0.00');
  expect(within(chicagoSection).getByLabelText('Add a surcharge on some days')).not.toBeChecked();
  expect(within(chicagoSection).queryByLabelText('Surcharge name')).toBeNull();
  expect(within(chicagoSection).getByText(/they are the defaults/)).toBeVisible();
  expect(screen.getByRole('link', { name: 'Payments' })).toHaveAttribute('aria-current', 'page');
});

test('saving sends the store ETag and the amounts in minor units', async () => {
  const user = userEvent.setup();
  let ifMatch: string | null = null;
  const saved = settings(chicago, {
    tipsEnabled: true,
    tipPercentages: [18, 20],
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
    deliveryFeeMinor: 499,
    currency: 'USD',
    surcharge: null,
  });
  await waitFor(async () =>
    expect(within(await section('Chicago')).getByLabelText('Delivery fee (USD)')).toHaveValue(
      '4.99',
    ),
  );
});

const weekend = {
  name: 'Weekend rate',
  percent: 12.5,
  onSundays: true,
  dates: ['2026-12-25', '2027-01-01'],
};

test('an owner adds a surcharge on Sundays and a holiday', async () => {
  const user = userEvent.setup();
  const saved = settings(chicago, { surcharge: weekend, saved: true, etag: '"etag-2"' });
  const sent = serve({
    ...me,
    [`GET ${path}`]: [page([settings(chicago)]), page([saved])],
    [`PUT ${path}/stores/${chicago.id}`]: Response.json(saved),
  });
  open('/manage/settings/payments');

  const form = within(await section('Chicago'));
  await user.click(form.getByLabelText('Add a surcharge on some days'));
  await user.type(form.getByLabelText('Surcharge name'), ' Weekend rate ');
  await user.type(form.getByLabelText('Surcharge (%)'), '12.5');
  await user.click(form.getByLabelText('Every Sunday'));
  await user.click(form.getByRole('button', { name: 'Add a holiday' }));
  expect(form.getByLabelText('Holiday 1')).toHaveFocus();
  await user.type(form.getByLabelText('Holiday 1'), '2026-12-25');
  await user.click(form.getByRole('button', { name: 'Save Chicago' }));

  expect(await screen.findByText('Chicago payment settings saved.')).toHaveFocus();
  expect(sent.find(({ method }) => method === 'PUT')?.body).toMatchObject({
    surcharge: { name: 'Weekend rate', percent: 12.5, onSundays: true, dates: ['2026-12-25'] },
  });
  expect(form.getByLabelText('Holiday 2')).toHaveValue('2027-01-01');
});

test('an owner takes a holiday off, and then the whole surcharge', async () => {
  const user = userEvent.setup();
  const before = settings(chicago, { surcharge: weekend, saved: true });
  const sent = serve({
    ...me,
    [`GET ${path}`]: page([before]),
    [`PUT ${path}/stores/${chicago.id}`]: [Response.json(before), Response.json(before)],
  });
  open('/manage/settings/payments');

  const form = within(await section('Chicago'));
  await user.click(form.getByRole('button', { name: 'Remove holiday 1' }));
  expect(form.getByRole('button', { name: 'Add a holiday' })).toHaveFocus();
  await user.click(form.getByRole('button', { name: 'Save Chicago' }));
  await screen.findByText('Chicago payment settings saved.');
  await user.click(form.getByLabelText('Add a surcharge on some days'));
  await user.click(form.getByRole('button', { name: 'Save Chicago' }));

  await waitFor(() =>
    expect(sent.filter(({ method }) => method === 'PUT').map(({ body }) => body)).toMatchObject([
      { surcharge: { ...weekend, dates: ['2027-01-01'] } },
      { surcharge: null },
    ]),
  );
});

test('a surcharge needs a name, a percent and a day', async () => {
  const user = userEvent.setup();
  const sent = serve({ ...me, [`GET ${path}`]: page([settings(chicago)]) });
  open('/manage/settings/payments');

  const form = within(await section('Chicago'));
  await user.click(form.getByLabelText('Add a surcharge on some days'));
  await user.click(form.getByRole('button', { name: 'Save Chicago' }));
  expect(await form.findByText('Enter a name of up to 40 characters.')).toBeVisible();
  expect(form.getByText('Enter a percent from 0.01 to 25, with up to 2 decimals.')).toBeVisible();
  expect(form.getByText('Choose Sundays, or add a holiday.')).toBeVisible();

  await user.type(form.getByLabelText('Surcharge name'), 'Holiday');
  await user.type(form.getByLabelText('Surcharge (%)'), '25.01');
  await user.click(form.getByRole('button', { name: 'Add a holiday' }));
  await user.click(form.getByRole('button', { name: 'Save Chicago' }));
  expect(await form.findByText('Enter a date.')).toBeVisible();
  expect(form.queryByText('Choose Sundays, or add a holiday.')).toBeNull();
  await user.type(form.getByLabelText('Holiday 1'), '2026-12-25');
  await user.click(form.getByRole('button', { name: 'Add a holiday' }));
  await user.type(form.getByLabelText('Holiday 2'), '2026-12-25');
  await user.click(form.getByRole('button', { name: 'Save Chicago' }));

  expect(await form.findByText('This date is already in the list.')).toBeVisible();
  expect(form.getByText('Enter a percent from 0.01 to 25, with up to 2 decimals.')).toBeVisible();
  fireEvent.change(form.getByLabelText('Holiday 1'), { target: { value: '2026-12-26' } });
  await waitFor(() => expect(form.queryByText('This date is already in the list.')).toBeNull());
  expect(sent.some(({ method }) => method === 'PUT')).toBe(false);
});

test('the message about days goes away once there is one', async () => {
  const user = userEvent.setup();
  serve({ ...me, [`GET ${path}`]: page([settings(chicago)]) });
  open('/manage/settings/payments');

  const form = within(await section('Chicago'));
  await user.click(form.getByLabelText('Add a surcharge on some days'));
  await user.click(form.getByRole('button', { name: 'Save Chicago' }));
  await form.findByText('Choose Sundays, or add a holiday.');
  await user.click(form.getByRole('button', { name: 'Add a holiday' }));

  await waitFor(() => expect(form.queryByText('Choose Sundays, or add a holiday.')).toBeNull());
});

test('a surcharge the API refuses says why at its field', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: page([settings(chicago, { surcharge: weekend })]),
    [`PUT ${path}/stores/${chicago.id}`]: problem(400, 'request.invalid', {
      errors: {
        'Surcharge.Percent': ['Not this percent.'],
        'Surcharge.Dates': ['Not these dates.'],
      },
    }),
  });
  open('/manage/settings/payments');

  const form = within(await section('Chicago'));
  await user.click(form.getByRole('button', { name: 'Save Chicago' }));

  expect(await form.findByText('Not this percent.')).toBeVisible();
  expect(form.getByText('Not these dates.')).toBeVisible();
});

test('the form checks the rules before sending', async () => {
  const user = userEvent.setup();
  const sent = serve({ ...me, [`GET ${path}`]: page([settings(chicago)]) });
  open('/manage/settings/payments');

  const form = await section('Chicago');
  await user.clear(within(form).getByLabelText('Tip choices (%)'));
  await user.type(within(form).getByLabelText('Tip choices (%)'), '10, 10, 60, 5');
  await user.click(within(form).getByRole('button', { name: 'Save Chicago' }));

  expect(await within(form).findByText(/Enter one to 3 different tips/)).toBeVisible();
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
  expect(screen.queryByText(/Someone changed this store/)).toBeNull();
  expect(within(await section('Chicago')).getByLabelText(/^Storefront: wallets/)).toHaveFocus();
});

test('a fee is saved in the currency it was typed in until the settings are reloaded', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: [
      page([settings(chicago)]),
      page([settings(chicago)], { currency: 'AUD' }),
      page([settings(chicago)], { currency: 'AUD' }),
    ],
    [`PUT ${path}/stores/${chicago.id}`]: [
      problem(412, 'request.precondition_failed'),
      Response.json(settings(chicago, { saved: true })),
    ],
  });
  const { queryClient } = open('/manage/settings/payments');
  const fee = within(await section('Chicago')).getByLabelText('Delivery fee (USD)');
  await user.clear(fee);
  await user.type(fee, '5');

  await act(() => queryClient.refetchQueries({ queryKey: ['payments'] }));
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)));
  expect(within(await section('Chicago')).getByLabelText('Delivery fee (USD)')).toBeVisible();
  await user.click(within(await section('Chicago')).getByRole('button', { name: 'Save Chicago' }));
  await user.click(await screen.findByRole('button', { name: 'Reload' }));
  expect(await screen.findByLabelText('Delivery fee (AUD)')).toBeVisible();
  await user.click(within(await section('Chicago')).getByRole('button', { name: 'Save Chicago' }));

  await waitFor(() =>
    expect(sent.filter(({ method }) => method === 'PUT').map(({ body }) => body)).toMatchObject([
      { currency: 'USD' },
      { currency: 'AUD' },
    ]),
  );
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
  expect(within(form).getByLabelText(/^Storefront: wallets/)).toBeDisabled();
  expect(within(form).queryByRole('button', { name: 'Save Chicago' })).toBeNull();
});

test('a refusal that is not about a field shows above the form and reloads the page', async () => {
  const user = userEvent.setup();
  const reason = "This is a shared demo restaurant, so its payment settings can't be changed.";
  const sent = serve({
    ...me,
    [`GET ${path}`]: page([settings(chicago)]),
    [`PUT ${path}/stores/${chicago.id}`]: problem(403, 'demo.action_blocked', { detail: reason }),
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

test('the storefront always takes cards, and wallets can be off', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: page([{ ...settings(chicago), webCard: false }]),
    [`PUT ${path}/stores/${chicago.id}`]: Response.json(settings(chicago)),
  });
  open('/manage/settings/payments');

  const form = await section('Chicago');
  expect(within(form).getByRole('group', { name: 'Ways to pay' })).toHaveAccessibleDescription(
    'The storefront always takes cards.',
  );
  await user.click(within(form).getByLabelText('Storefront: wallets (Apple Pay, Google Pay)'));
  await user.click(within(form).getByRole('button', { name: 'Save Chicago' }));

  await waitFor(() =>
    expect(sent.find(({ method }) => method === 'PUT')?.body).toMatchObject({
      webCard: true,
      webWallets: false,
    }),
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
